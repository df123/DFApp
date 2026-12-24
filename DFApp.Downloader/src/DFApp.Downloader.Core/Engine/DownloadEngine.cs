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
    private sealed class ActiveDownloadEntry
    {
        public readonly CancellationTokenSource Cts = new();
        public DownloadRouteKind Route = DownloadRouteKind.Cdn;
        public volatile bool RouteAssigned;
        public volatile bool RestartRequested;
        public volatile bool QuietPauseRequested;
    }

    private readonly DownloaderSettings _settings;
    private readonly DownloadRouteSelector _routeSelector;
    private readonly ILogger<DownloadEngine> _logger;
    private readonly ConcurrentDictionary<int, ActiveDownloadEntry> _activeDownloads = new();
    private readonly SemaphoreSlim _concurrencySemaphore;
    private int _runningDownloadCount;

    /// <summary>
    /// 取消后的宽限期：令牌触发后超过该时长仍未返回即判定下载库挂起，强制放弃任务
    /// </summary>
    private static readonly TimeSpan CancelGracePeriod = TimeSpan.FromMinutes(1);

    /// <summary>下载进度事件</summary>
    public event Action<DownloadProgress>? OnProgress;

    /// <summary>下载开始事件（拿到并发信号量、真正开始下载时触发）</summary>
    public event Action<int>? OnDownloadStarted;

    /// <summary>下载完成事件</summary>
    public event Action<int>? OnDownloadCompleted;

    /// <summary>下载失败事件</summary>
    public event Action<int, string>? OnDownloadFailed;

    /// <summary>看门狗请求重启且旧任务已彻底退出释放槽位后触发</summary>
    public event Action<int>? OnDownloadRestartRequested;

    /// <summary>因进入晚高峰静默时段被暂停并彻底退出后触发（重置为 Pending，不计失败/重试）</summary>
    public event Action<int>? OnDownloadQuietPaused;

    /// <summary>下载被普通暂停/取消并彻底退出后触发（用于清理幽灵速度）</summary>
    public event Action<int>? OnDownloadCanceled;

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
        var entry = new ActiveDownloadEntry();
        if (!_activeDownloads.TryAdd(item.Id, entry))
        {
            _logger.LogDebug("任务已在活跃下载登记中，跳过重复提交: {FileName}（ID {Id}）", item.FileName, item.Id);
            entry.Cts.Dispose();
            return Task.CompletedTask;
        }

        _ = Task.Run(async () =>
        {
            var outcome = DownloadOutcome.Canceled;
            string? failureMessage = null;
            var slotAcquired = false;
            try
            {
                await _concurrencySemaphore.WaitAsync(entry.Cts.Token);
                slotAcquired = true;
                Interlocked.Increment(ref _runningDownloadCount);

                var executeTask = ExecuteDownloadAsync(item, entry, entry.Cts.Token);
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
                    if (entry.Cts.IsCancellationRequested)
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
                    outcome = (entry.RestartRequested || entry.QuietPauseRequested)
                        ? DownloadOutcome.Canceled
                        : DownloadOutcome.Failed;
                    failureMessage = "下载挂起未响应取消，已强制放弃";
                    if (entry.RouteAssigned && !entry.QuietPauseRequested)
                    {
                        _routeSelector.ReportRouteIssue(item.DownloadUrl, entry.Route, failureMessage);
                    }
                }
                else
                {
                    (outcome, failureMessage) = await executeTask;
                }
            }
            catch (OperationCanceledException) when (entry.Cts.IsCancellationRequested)
            {
                _logger.LogInformation("下载已取消: {FileName}", item.FileName);
            }
            catch (OperationCanceledException ex)
            {
                _logger.LogWarning(ex, "下载超时（非主动取消）: {FileName}", item.FileName);
                outcome = DownloadOutcome.Failed;
                failureMessage = $"下载超时: {ex.Message}";
                if (entry.RouteAssigned && !entry.RestartRequested && !entry.QuietPauseRequested)
                {
                    _routeSelector.ReportRouteIssue(item.DownloadUrl, entry.Route, failureMessage);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "下载失败: {FileName}", item.FileName);
                outcome = DownloadOutcome.Failed;
                failureMessage = ex.Message;
            }
            finally
            {
                // 仅移除本次提交自身对应的登记，防止旧任务误删新任务
                ((ICollection<KeyValuePair<int, ActiveDownloadEntry>>)_activeDownloads)
                    .Remove(new KeyValuePair<int, ActiveDownloadEntry>(item.Id, entry));
                if (slotAcquired)
                {
                    Interlocked.Decrement(ref _runningDownloadCount);
                    _concurrencySemaphore.Release();
                }

                var shouldRestart = entry.RestartRequested;
                var quietPaused = entry.QuietPauseRequested;
                entry.Cts.Dispose();

                if (outcome == DownloadOutcome.Success)
                {
                    OnDownloadCompleted?.Invoke(item.Id);
                }
                else if (quietPaused)
                {
                    OnDownloadQuietPaused?.Invoke(item.Id);
                }
                else if (shouldRestart)
                {
                    OnDownloadRestartRequested?.Invoke(item.Id);
                }
                else if (outcome == DownloadOutcome.Failed && failureMessage != null)
                {
                    OnDownloadFailed?.Invoke(item.Id, failureMessage);
                }
                else
                {
                    OnDownloadCanceled?.Invoke(item.Id);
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
        if (_activeDownloads.TryGetValue(itemId, out var entry))
        {
            entry.Cts.Cancel();
        }
    }

    /// <summary>
    /// 进入静默时段时暂停全部活跃下载：标记 QuietPauseRequested 后取消，
    /// 退出后由 OnDownloadQuietPaused 回调重置为 Pending（不扣重试次数、不触发线路冷却）
    /// </summary>
    public int PauseAllForQuietHours()
    {
        var count = 0;
        foreach (var entry in _activeDownloads.Values)
        {
            if (entry.QuietPauseRequested)
            {
                continue;
            }
            entry.QuietPauseRequested = true;
            try
            {
                entry.Cts.Cancel();
                count++;
            }
            catch (ObjectDisposedException)
            {
            }
        }
        return count;
    }

    /// <summary>
    /// 获取活跃任务当前实际使用的线路
    /// </summary>
    public bool TryGetActiveRoute(int itemId, out DownloadRouteKind route)
    {
        if (_activeDownloads.TryGetValue(itemId, out var entry) && entry.RouteAssigned)
        {
            route = entry.Route;
            return true;
        }

        route = DownloadRouteKind.Cdn;
        return false;
    }

    /// <summary>
    /// 看门狗请求卡死重启：标记重启并取消当前任务，待其彻底退出释放槽位后由回调重新入队；
    /// 若任务不在活跃字典中（孤儿记录）则返回 false，由调用方直接清理并重新入队。
    /// </summary>
    public bool RequestStallRestart(int itemId)
    {
        if (_activeDownloads.TryGetValue(itemId, out var entry))
        {
            entry.RestartRequested = true;
            entry.Cts.Cancel();
            return true;
        }

        return false;
    }

    /// <summary>
    /// 执行单个下载任务：基于 Downloader 库，自动多分片并行、断点续传、失败重试。
    /// 返回下载结果与失败信息，由调用方在清理完成后统一触发完成/失败回调。
    /// </summary>
    private async Task<(DownloadOutcome Outcome, string? FailureMessage)> ExecuteDownloadAsync(
        DownloadItem item,
        ActiveDownloadEntry entry,
        CancellationToken cancellationToken)
    {
        // 通知外部：已获得并发槽位，真正开始下载（用于刷新 UpdatedAt，使其在列表中排到前面）
        OnDownloadStarted?.Invoke(item.Id);

        var route = DownloadRouteKind.Cdn;
        var routeAcquired = false;
        if (Uri.TryCreate(item.DownloadUrl, UriKind.Absolute, out var uri))
        {
            route = await _routeSelector.SelectRouteForDownloadAsync(uri, cancellationToken);
            routeAcquired = true;
        }
        entry.Route = route;
        entry.RouteAssigned = true;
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
                if (cancellationToken.IsCancellationRequested)
                {
                    tcs.TrySetCanceled(cancellationToken);
                }
                else
                {
                    // 下载库内部超时或中断也可能标记 Cancelled，不能误判为用户主动取消
                    tcs.TrySetException(e.Error ?? new TimeoutException("下载库内部超时或连接中断导致取消"));
                }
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
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.LogInformation("下载已取消: {FileName}", item.FileName);
            return (DownloadOutcome.Canceled, null);
        }
        catch (OperationCanceledException ex)
        {
            var reason = $"下载超时（{ex.Message}）";
            _logger.LogWarning(ex, "下载超时 [{Route}]: {FileName}", route, item.FileName);
            if (!entry.RestartRequested && !entry.QuietPauseRequested)
            {
                _routeSelector.ReportRouteIssue(item.DownloadUrl, route, reason);
            }
            return (DownloadOutcome.Failed, reason);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "下载失败 [{Route}]: {FileName}", route, item.FileName);
            if (!entry.RestartRequested && !entry.QuietPauseRequested)
            {
                _routeSelector.ReportRouteIssue(item.DownloadUrl, route, ex.Message);
            }
            return (DownloadOutcome.Failed, ex.Message);
        }
        finally
        {
            service.DownloadFileCompleted -= onCompleted;
            if (routeAcquired)
            {
                _routeSelector.ReleaseRoute(item.DownloadUrl, route);
            }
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
            // 缓冲从默认 1KB 提升至 64KB，减少高频异步读与回调开销
            BufferBlockSize = 65536,
            MaxTryAgainOnFailure = 5,
            // 单块读取超时放宽至 30 秒，减少跨境丢包重传导致的误超时
            BlockTimeout = 30_000,
            // HttpClient 总超时放宽至 30 分钟，避免慢速大视频被默认 100 秒强杀；卡死仍由 6 分钟无进度看门狗接管
            HttpClientTimeout = 1_800_000,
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
                    // 凡配置了双路映射的域名，Direct 与 Cdn 均打 DSCP 绕过路由器 Xray，确保两路走各自独立 WAN 出口
                    if (_routeSelector.TryGetDirectIp(host, out _))
                    {
                        _routeSelector.ApplyDirectSocketOptions(socket);
                    }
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
    /// 判断指定任务是否仍在引擎活跃登记中（含排队等待并发槽位与正在执行）
    /// </summary>
    public bool IsItemActive(int itemId) => _activeDownloads.ContainsKey(itemId);

    /// <summary>
    /// 实际占用并发槽位正在下载的任务数
    /// </summary>
    public int ActiveDownloadCount => Volatile.Read(ref _runningDownloadCount);
}
