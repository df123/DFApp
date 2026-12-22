using System.Collections.Concurrent;
using System.ComponentModel;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using DFApp.Downloader.Core.Configuration;
using DFApp.Downloader.Core.Entities;
using DFApp.Downloader.Core.Models;
using Downloader;
using Microsoft.Extensions.Logging;

namespace DFApp.Downloader.Core.Engine;

/// <summary>
/// 下载引擎，管理并发下载任务。底层使用 Downloader（bezzad）库完成多分片并行下载，
/// 并结合 DownloadRouteSelector 实现直连源站与 CDN 双路择优与故障切换。
/// </summary>
public class DownloadEngine
{
    private readonly DownloaderSettings _settings;
    private readonly DownloadRouteSelector _routeSelector;
    private readonly ILogger<DownloadEngine> _logger;
    private readonly ConcurrentDictionary<int, CancellationTokenSource> _activeDownloads = new();
    private readonly SemaphoreSlim _concurrencySemaphore;

    /// <summary>
    /// 取消后的宽限期：令牌触发后超过该时长仍未返回即判定下载库挂起，强制放弃任务
    /// </summary>
    private static readonly TimeSpan CancelGracePeriod = TimeSpan.FromMinutes(2);

    /// <summary>下载进度事件</summary>
    public event Action<DownloadProgress>? OnProgress;

    /// <summary>下载开始事件（拿到并发信号量、真正开始下载时触发）</summary>
    public event Action<int>? OnDownloadStarted;

    /// <summary>下载完成事件</summary>
    public event Action<int>? OnDownloadCompleted;

    /// <summary>下载失败事件</summary>
    public event Action<int, string>? OnDownloadFailed;

    public DownloadEngine(DownloaderSettings settings, DownloadRouteSelector routeSelector, ILogger<DownloadEngine> logger)
    {
        _settings = settings;
        _routeSelector = routeSelector;
        _logger = logger;
        _concurrencySemaphore = new SemaphoreSlim(settings.MaxConcurrentDownloads);
    }

    /// <summary>下载结果</summary>
    private enum DownloadOutcome
    {
        /// <summary>成功</summary>
        Success,

        /// <summary>失败</summary>
        Failed,

        /// <summary>已取消</summary>
        Canceled
    }

    /// <summary>
    /// 提交下载任务。立即返回，下载在后台执行；
    /// 并发由 _concurrencySemaphore 控制，避免阻塞队列处理器导致只能串行下载。
    /// </summary>
    public Task SubmitDownloadAsync(DownloadItem item)
    {
        var cts = new CancellationTokenSource();
        _activeDownloads[item.Id] = cts;

        _ = Task.Run(async () =>
        {
            var outcome = DownloadOutcome.Canceled;
            string? failureMessage = null;
            var slotAcquired = false;
            try
            {
                await _concurrencySemaphore.WaitAsync(cts.Token);
                slotAcquired = true;

                var executeTask = ExecuteDownloadAsync(item, cts.Token);
                var abandoned = false;
                DateTime? cancelObservedAt = null;
                while (!executeTask.IsCompleted)
                {
                    await Task.WhenAny(executeTask, Task.Delay(TimeSpan.FromSeconds(10)));
                    if (executeTask.IsCompleted)
                    {
                        break;
                    }

                    // 取消宽限：下载库个别挂起路径不响应取消令牌；令牌触发后超过宽限期
                    // 仍未返回即判定挂死，强制放弃并回收并发槽位，防止一个任务拖死整个引擎。
                    // 被放弃的后台任务不再持有槽位与登记，其残留句柄由下次重试的临时文件清理兜底。
                    if (cts.IsCancellationRequested)
                    {
                        cancelObservedAt ??= DateTime.UtcNow;
                        if (DateTime.UtcNow - cancelObservedAt.Value > CancelGracePeriod)
                        {
                            _logger.LogError(
                                "下载取消后 {Seconds:F0} 秒仍未返回（下载库挂起），强制放弃并回收并发槽位: {FileName}（ID {Id}）",
                                CancelGracePeriod.TotalSeconds, item.FileName, item.Id);
                            abandoned = true;
                            break;
                        }
                    }
                }

                if (abandoned)
                {
                    outcome = DownloadOutcome.Failed;
                    failureMessage = "下载挂起未响应取消，已强制放弃";
                    _routeSelector.ReportRouteIssue(item.DownloadUrl, failureMessage);
                }
                else
                {
                    (outcome, failureMessage) = await executeTask;
                }
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("下载已取消: {FileName}", item.FileName);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "下载失败: {FileName}", item.FileName);
                outcome = DownloadOutcome.Failed;
                failureMessage = ex.Message;
            }
            finally
            {
                // 先清理活动下载登记并释放并发槽位，再触发完成/失败回调：
                // 失败回调会立即重新入队，若回调先于清理执行，重试任务会覆盖/被误删同一活动条目。
                // 仅在实际获得过槽位时才释放，等待槽位期间被取消的提交不得误增计数。
                _activeDownloads.TryRemove(item.Id, out _);
                if (slotAcquired)
                {
                    _concurrencySemaphore.Release();
                }

                if (outcome == DownloadOutcome.Success)
                {
                    OnDownloadCompleted?.Invoke(item.Id);
                }
                else if (outcome == DownloadOutcome.Failed && failureMessage != null)
                {
                    OnDownloadFailed?.Invoke(item.Id, failureMessage);
                }
            }
        });

        return Task.CompletedTask;
    }

    /// <summary>
    /// 暂停下载（取消正在进行的任务；恢复时会重新入队整文件重下）
    /// </summary>
    public void PauseDownload(int itemId)
    {
        if (_activeDownloads.TryGetValue(itemId, out var cts))
        {
            cts.Cancel();
        }
    }

    /// <summary>
    /// 执行单个下载任务：基于 Downloader 库，自动多分片并行、断点续传、失败重试。
    /// 返回下载结果与失败信息，由调用方在清理完成后统一触发完成/失败回调。
    /// </summary>
    private async Task<(DownloadOutcome Outcome, string? FailureMessage)> ExecuteDownloadAsync(DownloadItem item, CancellationToken cancellationToken)
    {
        // 通知外部：已获得并发槽位，真正开始下载（用于刷新 UpdatedAt，使其在列表中排到前面）
        OnDownloadStarted?.Invoke(item.Id);

        var route = DownloadRouteKind.Cdn;
        if (Uri.TryCreate(item.DownloadUrl, UriKind.Absolute, out var uri))
        {
            route = await _routeSelector.SelectRouteForDownloadAsync(uri, cancellationToken);
        }
        _logger.LogInformation("开始下载 [{Route}]: {FileName}", route, item.FileName);

        using var service = new DownloadService(BuildConfiguration(route));

        // 进度：库直接给出已下载字节与瞬时速度
        service.DownloadProgressChanged += (_, e) =>
        {
            OnProgress?.Invoke(new DownloadProgress
            {
                DownloadItemId = item.Id,
                DownloadedBytes = e.ReceivedBytesSize,
                TotalBytes = e.TotalBytesToReceive > 0 ? e.TotalBytesToReceive : item.FileSize,
                SpeedBytesPerSecond = e.BytesPerSecondSpeed
            });
        };

        // 完成结果：库以 DownloadFileCompleted 事件交付成败（任务本身不一定抛异常），用 TCS 桥接以获得确定结果
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        EventHandler<AsyncCompletedEventArgs> onCompleted = (_, e) =>
        {
            if (e.Cancelled)
            {
                tcs.TrySetCanceled();
            }
            else if (e.Error != null)
            {
                tcs.TrySetException(e.Error);
            }
            else
            {
                tcs.TrySetResult(true);
            }
        };
        service.DownloadFileCompleted += onCompleted;

        try
        {
            await service.DownloadFileTaskAsync(item.DownloadUrl, item.LocalPath, cancellationToken);
            // 以完成事件为准，确认最终结果（成功时立即返回，失败/取消时抛出对应异常）
            await tcs.Task;
            _routeSelector.ReportRouteSuccess(item.DownloadUrl, route);
            return (DownloadOutcome.Success, null);
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("下载已取消: {FileName}", item.FileName);
            return (DownloadOutcome.Canceled, null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "下载失败 [{Route}]: {FileName}", route, item.FileName);
            _routeSelector.ReportRouteIssue(item.DownloadUrl, ex.Message);
            return (DownloadOutcome.Failed, ex.Message);
        }
        finally
        {
            service.DownloadFileCompleted -= onCompleted;
        }
    }

    /// <summary>
    /// 构建下载库配置：多分片并行、Apache Basic Auth、禁用系统代理、按线路解析 IP、失败自动重试。
    /// </summary>
    private DownloadConfiguration BuildConfiguration(DownloadRouteKind route)
    {
        var chunkCount = Math.Max(1, _settings.MaxSegmentsPerFile);

        var config = new DownloadConfiguration
        {
            ChunkCount = chunkCount,
            ParallelDownload = true,
            ParallelCount = chunkCount,
            MaxTryAgainOnFailure = 3,
            // 禁用系统代理并通过 ConnectCallback 实现直连源站 IPv4 与 CDN IPv4 切换（保留 TLS SNI）
            CustomHttpMessageHandlerFactory = () => CreateHttpHandler(route)
        };

        // Apache Basic Auth（与原 SegmentDownloader.SetBasicAuth 等价）
        if (!string.IsNullOrEmpty(_settings.ApacheUsername))
        {
            var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_settings.ApacheUsername}:{SettingsSecrets.ApachePassword(_settings)}"));
            config.RequestConfiguration.Authorization = new AuthenticationHeaderValue("Basic", credentials);
        }

        return config;
    }

    private SocketsHttpHandler CreateHttpHandler(DownloadRouteKind route)
    {
        return new SocketsHttpHandler
        {
            UseProxy = false,
            ConnectTimeout = TimeSpan.FromSeconds(15),
            ConnectCallback = async (context, token) =>
            {
                var host = context.DnsEndPoint.Host;
                var port = context.DnsEndPoint.Port;
                IPAddress[] addresses;

                if (route == DownloadRouteKind.Direct && _routeSelector.TryGetDirectIp(host, out var directIp))
                {
                    addresses = [directIp];
                }
                else
                {
                    var resolved = await Dns.GetHostAddressesAsync(host, token);
                    if (_settings.PreferIPv4)
                    {
                        var ipv4 = resolved.Where(ip => ip.AddressFamily == AddressFamily.InterNetwork).ToArray();
                        addresses = ipv4.Length > 0 ? ipv4 : resolved;
                    }
                    else
                    {
                        addresses = resolved;
                    }
                }

                Exception? lastEx = null;
                foreach (var ip in addresses)
                {
                    var socket = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                    try
                    {
                        using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                        connectCts.CancelAfter(TimeSpan.FromSeconds(15));
                        await socket.ConnectAsync(ip, port, connectCts.Token);
                        return new NetworkStream(socket, ownsSocket: true);
                    }
                    catch (Exception ex) when (ex is SocketException or OperationCanceledException && !token.IsCancellationRequested)
                    {
                        lastEx = ex;
                        socket.Dispose();
                    }
                    catch
                    {
                        socket.Dispose();
                        throw;
                    }
                }

                throw lastEx ?? new SocketException((int)SocketError.HostNotFound);
            }
        };
    }

    /// <summary>
    /// 活跃下载数
    /// </summary>
    public int ActiveDownloadCount => _activeDownloads.Count;
}
