using System.Buffers;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using DFApp.Downloader.Core.Configuration;
using DFApp.Downloader.Core.Entities;
using DFApp.Downloader.Core.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Win32.SafeHandles;

namespace DFApp.Downloader.Core.Engine;

/// <summary>
/// 原生动态分片下载引擎：使用 .NET SocketsHttpHandler + RandomAccess 实现
/// 动态小分片队列（Work-Stealing）、HTTP/1.1 Keep-Alive 复用高速 TCP 连接，
/// 以及慢连接主动淘汰重摇源端口（规避联通等出口 ECMP 单流哈希劣化）。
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

    private sealed class DownloadPiece
    {
        public long Start { get; init; }
        public long End { get; init; }
        public long NextOffset { get; set; }
        public int ErrorAttempts { get; set; }
        public int SlowEvictions { get; set; }
    }

    private readonly DownloaderSettings _settings;
    private readonly DownloadRouteSelector _routeSelector;
    private readonly ILogger<DownloadEngine> _logger;
    private readonly ConcurrentDictionary<int, ActiveDownloadEntry> _activeDownloads = new();
    private readonly SemaphoreSlim _concurrencySemaphore;
    private int _runningDownloadCount;

    /// <summary>取消后的宽限期：令牌触发后超过该时长仍未返回即强制放弃并回收并发槽位</summary>
    private static readonly TimeSpan CancelGracePeriod = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan HeaderTimeout = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan ReadChunkTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ProgressReportInterval = TimeSpan.FromMilliseconds(500);
    private const int ReadBufferSize = 65536;
    private const int MaxPieceErrorAttempts = 8;
    private const int MaxHeadProbeAttempts = 3;
    private const double FastWorkerSpeedThresholdBps = 300 * 1024;
    private const double SlowEvictSpeedThresholdBps = 150 * 1024;
    private const double FallbackEvictSpeedThresholdBps = 15 * 1024;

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

    private enum DownloadOutcome
    {
        Success,
        Failed,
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

                    if (entry.Cts.IsCancellationRequested)
                    {
                        cancelObservedAt ??= DateTime.UtcNow;
                        if (DateTime.UtcNow - cancelObservedAt.Value > CancelGracePeriod)
                        {
                            _logger.LogError(
                                "下载取消后 {Seconds:F0} 秒仍未返回，强制放弃并回收并发槽位: {FileName}（ID {Id}）",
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
    /// 暂停下载（取消正在进行的任务）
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
    /// 判断指定任务是否仍在引擎活跃登记中（含排队等待并发槽位与正在执行）
    /// </summary>
    public bool IsItemActive(int itemId) => _activeDownloads.ContainsKey(itemId);

    /// <summary>
    /// 实际占用并发槽位正在下载的任务数
    /// </summary>
    public int ActiveDownloadCount => Volatile.Read(ref _runningDownloadCount);

    private async Task<(DownloadOutcome Outcome, string? FailureMessage)> ExecuteDownloadAsync(
        DownloadItem item,
        ActiveDownloadEntry entry,
        CancellationToken cancellationToken)
    {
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

        var tempPath = item.LocalPath + ".download";
        try
        {
            await DownloadWithDynamicPiecesAsync(item, tempPath, route, cancellationToken);
            _routeSelector.ReportRouteSuccess(item.DownloadUrl, route);
            return (DownloadOutcome.Success, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            TryDeleteFile(tempPath);
            _logger.LogInformation("下载已取消: {FileName}", item.FileName);
            return (DownloadOutcome.Canceled, null);
        }
        catch (OperationCanceledException ex)
        {
            TryDeleteFile(tempPath);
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
            TryDeleteFile(tempPath);
            _logger.LogError(ex, "下载失败 [{Route}]: {FileName}", route, item.FileName);
            if (!entry.RestartRequested && !entry.QuietPauseRequested)
            {
                _routeSelector.ReportRouteIssue(item.DownloadUrl, route, ex.Message);
            }
            return (DownloadOutcome.Failed, ex.Message);
        }
        finally
        {
            if (routeAcquired)
            {
                _routeSelector.ReleaseRoute(item.DownloadUrl, route);
            }
        }
    }

    private async Task DownloadWithDynamicPiecesAsync(
        DownloadItem item,
        string tempPath,
        DownloadRouteKind route,
        CancellationToken cancellationToken)
    {
        var dir = Path.GetDirectoryName(item.LocalPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }
        TryDeleteFile(tempPath);

        var (totalBytes, supportsRange) = await ProbeFileAsync(item, route, cancellationToken);
        if (totalBytes == 0)
        {
            await using (File.Create(tempPath)) { }
            File.Move(tempPath, item.LocalPath, overwrite: true);
            ReportProgress(item.Id, 0, 0, 0);
            return;
        }

        var pieceSize = Math.Clamp(_settings.SegmentSize, 1 * 1024 * 1024L, 16 * 1024 * 1024L);
        var maxWorkers = Math.Max(1, _settings.MaxSegmentsPerFile);

        if (!supportsRange || totalBytes <= 0 || totalBytes <= pieceSize || maxWorkers <= 1)
        {
            await DownloadSingleStreamAsync(item, tempPath, route, totalBytes, cancellationToken);
            File.Move(tempPath, item.LocalPath, overwrite: true);
            return;
        }

        var pieceCount = (int)((totalBytes + pieceSize - 1) / pieceSize);
        var workerCount = Math.Min(maxWorkers, pieceCount);
        var pieceQueue = new ConcurrentQueue<DownloadPiece>();
        using var pieceSignal = new SemaphoreSlim(0);
        for (long start = 0; start < totalBytes; start += pieceSize)
        {
            var end = Math.Min(start + pieceSize - 1, totalBytes - 1);
            pieceQueue.Enqueue(new DownloadPiece { Start = start, End = end, NextOffset = start });
            pieceSignal.Release();
        }

        long remainingBytes = totalBytes;
        long downloadedBytes = 0;
        int fastWorkerObserved = 0;
        int totalEvictions = 0;
        Exception? fatalError = null;

        using var doneCts = new CancellationTokenSource();
        using var failCts = new CancellationTokenSource();
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, doneCts.Token, failCts.Token);
        var linkedToken = linkedCts.Token;

        var totalSw = Stopwatch.StartNew();
        using var progressCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var progressTask = RunProgressReporterAsync(
            item.Id,
            () => Interlocked.Read(ref downloadedBytes),
            totalBytes,
            progressCts.Token);

        SafeFileHandle? fileHandle = null;
        try
        {
            fileHandle = File.OpenHandle(
                tempPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                FileOptions.Asynchronous | FileOptions.RandomAccess,
                preallocationSize: totalBytes);
            RandomAccess.SetLength(fileHandle, totalBytes);

            var handle = fileHandle;
            var workers = new Task[workerCount];
            for (var i = 0; i < workerCount; i++)
            {
                var workerId = i + 1;
                workers[i] = Task.Run(() => RunPieceWorkerAsync(
                    workerId,
                    item,
                    route,
                    handle,
                    pieceQueue,
                    pieceSignal,
                    pieceSize,
                    () => Interlocked.Read(ref remainingBytes),
                    delta =>
                    {
                        Interlocked.Add(ref downloadedBytes, delta);
                        return Interlocked.Add(ref remainingBytes, -delta);
                    },
                    () => Volatile.Write(ref fastWorkerObserved, 1),
                    () => Volatile.Read(ref fastWorkerObserved) == 1,
                    () => Interlocked.Increment(ref totalEvictions),
                    () => doneCts.Cancel(),
                    ex =>
                    {
                        if (Interlocked.CompareExchange(ref fatalError, ex, null) == null)
                        {
                            failCts.Cancel();
                        }
                    },
                    cancellationToken,
                    linkedToken), CancellationToken.None);
            }

            await Task.WhenAll(workers);
        }
        finally
        {
            progressCts.Cancel();
            try
            {
                await progressTask;
            }
            catch (OperationCanceledException)
            {
            }
            fileHandle?.Dispose();
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (fatalError != null)
        {
            throw fatalError;
        }

        var left = Interlocked.Read(ref remainingBytes);
        if (left != 0)
        {
            throw new IOException($"文件分片未全部完成，剩余 {left} 字节");
        }

        File.Move(tempPath, item.LocalPath, overwrite: true);
        var elapsedSec = Math.Max(totalSw.Elapsed.TotalSeconds, 0.01);
        ReportProgress(item.Id, totalBytes, totalBytes, totalBytes / elapsedSec);
        _logger.LogInformation(
            "动态分片完成 [{Route}]: {FileName}（{SizeMB:F1} MB，{Workers} 线程，耗时 {Elapsed:F1}s，均速 {AvgKB:F1} KB/s，重摇慢连接 {Evictions} 次）",
            route, item.FileName, totalBytes / 1048576.0, workerCount, elapsedSec, totalBytes / 1024.0 / elapsedSec, totalEvictions);
    }

    private async Task RunPieceWorkerAsync(
        int workerId,
        DownloadItem item,
        DownloadRouteKind route,
        SafeFileHandle fileHandle,
        ConcurrentQueue<DownloadPiece> pieceQueue,
        SemaphoreSlim pieceSignal,
        long pieceSize,
        Func<long> getRemainingBytes,
        Func<int, long> addDownloadedAndGetRemaining,
        Action markFastObserved,
        Func<bool> isFastObserved,
        Func<int> incrementEvictions,
        Action signalAllDone,
        Action<Exception> signalFatalError,
        CancellationToken outerToken,
        CancellationToken linkedToken)
    {
        HttpClient? client = null;
        var buffer = ArrayPool<byte>.Shared.Rent(ReadBufferSize);
        try
        {
            while (!linkedToken.IsCancellationRequested)
            {
                if (getRemainingBytes() <= 0)
                {
                    signalAllDone();
                    break;
                }

                try
                {
                    await pieceSignal.WaitAsync(linkedToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                if (!pieceQueue.TryDequeue(out var piece))
                {
                    continue;
                }

                if (piece.NextOffset > piece.End)
                {
                    continue;
                }

                client ??= CreateWorkerClient(route);
                var evictAsSlow = false;
                var pieceSw = Stopwatch.StartNew();
                long pieceRead = 0;

                try
                {
                    using var req = new HttpRequestMessage(HttpMethod.Get, item.DownloadUrl);
                    req.Headers.Range = new RangeHeaderValue(piece.NextOffset, piece.End);

                    using var headerCts = CancellationTokenSource.CreateLinkedTokenSource(linkedToken);
                    headerCts.CancelAfter(HeaderTimeout);
                    using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, headerCts.Token);

                    if (resp.StatusCode != HttpStatusCode.PartialContent)
                    {
                        throw new HttpRequestException($"分片请求未返回 206（实际 {(int)resp.StatusCode}）");
                    }

                    await using var stream = await resp.Content.ReadAsStreamAsync(headerCts.Token);
                    while (piece.NextOffset <= piece.End && !linkedToken.IsCancellationRequested)
                    {
                        var expectedLeft = (int)Math.Min(buffer.Length, piece.End - piece.NextOffset + 1);
                        using var readCts = CancellationTokenSource.CreateLinkedTokenSource(linkedToken);
                        readCts.CancelAfter(ReadChunkTimeout);
                        var n = await stream.ReadAsync(buffer.AsMemory(0, expectedLeft), readCts.Token);
                        if (n <= 0)
                        {
                            break;
                        }

                        var writeOffset = piece.NextOffset;
                        await RandomAccess.WriteAsync(fileHandle, buffer.AsMemory(0, n), writeOffset, linkedToken);
                        piece.NextOffset = writeOffset + n;
                        pieceRead += n;

                        var remainingAfter = addDownloadedAndGetRemaining(n);
                        var elapsed = pieceSw.Elapsed.TotalSeconds;
                        var pieceSpeed = elapsed > 0.05 ? pieceRead / elapsed : 0;

                        if (pieceSpeed >= FastWorkerSpeedThresholdBps && (elapsed >= 0.5 || piece.NextOffset > piece.End))
                        {
                            markFastObserved();
                        }

                        if (remainingAfter <= 0)
                        {
                            signalAllDone();
                            break;
                        }

                        // 慢连接淘汰：抽中拥塞 ECMP 源端口时立即断连重摇，并放回剩余区间让高速连接抢跑接管
                        if (piece.NextOffset <= piece.End && ShouldEvictSlowConnection(isFastObserved(), piece.SlowEvictions, elapsed, pieceSpeed, remainingAfter <= pieceSize))
                        {
                            evictAsSlow = true;
                            break;
                        }
                    }

                    if (evictAsSlow)
                    {
                        var evictCount = incrementEvictions();
                        piece.SlowEvictions++;
                        _logger.LogDebug(
                            "慢连接淘汰重摇 [W{Worker}/{Route}]: {FileName} 分片 {Start} 速率 {Speed:F1} KB/s（累计 {Count} 次）",
                            workerId, route, item.FileName, piece.Start,
                            pieceRead / 1024.0 / Math.Max(pieceSw.Elapsed.TotalSeconds, 0.1), evictCount);

                        client.Dispose();
                        client = null;
                        pieceQueue.Enqueue(piece);
                        pieceSignal.Release();
                        continue;
                    }

                    if (piece.NextOffset <= piece.End && !linkedToken.IsCancellationRequested)
                    {
                        // 服务端提前结束流，换新连接继续剩余区间
                        throw new IOException($"分片响应提前结束（尚余 {piece.End - piece.NextOffset + 1} 字节）");
                    }
                }
                catch (OperationCanceledException) when (linkedToken.IsCancellationRequested)
                {
                    if (!outerToken.IsCancellationRequested && piece.NextOffset <= piece.End)
                    {
                        pieceQueue.Enqueue(piece);
                        pieceSignal.Release();
                    }
                    break;
                }
                catch (Exception ex)
                {
                    client?.Dispose();
                    client = null;

                    if (linkedToken.IsCancellationRequested)
                    {
                        break;
                    }

                    piece.ErrorAttempts++;
                    if (piece.NextOffset <= piece.End)
                    {
                        if (piece.ErrorAttempts > MaxPieceErrorAttempts)
                        {
                            signalFatalError(new IOException($"分片 {piece.Start}-{piece.End} 连续失败 {piece.ErrorAttempts} 次: {ex.Message}", ex));
                            break;
                        }

                        pieceQueue.Enqueue(piece);
                        pieceSignal.Release();
                    }

                    try
                    {
                        await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(3000, 400 * piece.ErrorAttempts)), linkedToken);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }
            }
        }
        finally
        {
            client?.Dispose();
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static bool ShouldEvictSlowConnection(
        bool fastWorkerObserved,
        int pieceSlowEvictions,
        double elapsedSeconds,
        double speedBps,
        bool isEndGame)
    {
        if (fastWorkerObserved)
        {
            var wait = isEndGame ? 3.5 : 6.0;
            return elapsedSeconds >= wait && speedBps < SlowEvictSpeedThresholdBps;
        }

        if (pieceSlowEvictions < 3)
        {
            return elapsedSeconds >= 8.0 && speedBps < SlowEvictSpeedThresholdBps;
        }

        // 连续多次重摇均无高速端口时放宽至 15s / 15KB/s，保证全网真慢时段也能稳定下完
        return elapsedSeconds >= 15.0 && speedBps < FallbackEvictSpeedThresholdBps;
    }

    private async Task<(long TotalBytes, bool SupportsRange)> ProbeFileAsync(
        DownloadItem item,
        DownloadRouteKind route,
        CancellationToken cancellationToken)
    {
        Exception? lastEx = null;
        for (var attempt = 1; attempt <= MaxHeadProbeAttempts; attempt++)
        {
            using var client = CreateWorkerClient(route);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(HeaderTimeout);
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Head, item.DownloadUrl);
                using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token);
                if (resp.StatusCode == HttpStatusCode.MethodNotAllowed)
                {
                    return (item.FileSize, false);
                }

                if ((int)resp.StatusCode >= 400 && (int)resp.StatusCode < 500 &&
                    resp.StatusCode != HttpStatusCode.RequestTimeout &&
                    resp.StatusCode != HttpStatusCode.TooManyRequests)
                {
                    throw new HttpRequestException($"HEAD 探测失败: HTTP {(int)resp.StatusCode} {resp.ReasonPhrase}", null, resp.StatusCode);
                }

                resp.EnsureSuccessStatusCode();
                var total = resp.Content.Headers.ContentLength ?? item.FileSize;
                var supportsRange = resp.Headers.AcceptRanges.Any(v =>
                    string.Equals(v, "bytes", StringComparison.OrdinalIgnoreCase));
                return (total, supportsRange);
            }
            catch (HttpRequestException ex) when (ex.StatusCode is >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError
                                                  && ex.StatusCode != HttpStatusCode.RequestTimeout
                                                  && ex.StatusCode != HttpStatusCode.TooManyRequests)
            {
                throw;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                lastEx = ex;
                _logger.LogDebug(ex, "HEAD 探测第 {Attempt}/{Max} 次失败 [{Route}]: {FileName}",
                    attempt, MaxHeadProbeAttempts, route, item.FileName);
            }
        }

        throw lastEx ?? new TimeoutException("HEAD 探测失败");
    }

    private async Task DownloadSingleStreamAsync(
        DownloadItem item,
        string tempPath,
        DownloadRouteKind route,
        long expectedTotalBytes,
        CancellationToken cancellationToken)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(ReadBufferSize);
        try
        {
            for (var attempt = 0; attempt < 4; attempt++)
            {
                using var client = CreateWorkerClient(route);
                using var headerCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                headerCts.CancelAfter(HeaderTimeout);

                using var req = new HttpRequestMessage(HttpMethod.Get, item.DownloadUrl);
                using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, headerCts.Token);
                resp.EnsureSuccessStatusCode();

                var totalBytes = resp.Content.Headers.ContentLength ?? expectedTotalBytes;
                long received = 0;
                var sw = Stopwatch.StartNew();
                var lastReportMs = 0L;
                var lastReportBytes = 0L;
                var evictAsSlow = false;

                await using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, ReadBufferSize, FileOptions.Asynchronous))
                await using (var stream = await resp.Content.ReadAsStreamAsync(headerCts.Token))
                {
                    while (!cancellationToken.IsCancellationRequested)
                    {
                        using var readCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                        readCts.CancelAfter(ReadChunkTimeout);
                        var n = await stream.ReadAsync(buffer.AsMemory(0, ReadBufferSize), readCts.Token);
                        if (n <= 0)
                        {
                            break;
                        }

                        await fs.WriteAsync(buffer.AsMemory(0, n), cancellationToken);
                        received += n;

                        var nowMs = sw.ElapsedMilliseconds;
                        if (nowMs - lastReportMs >= 300)
                        {
                            var dt = Math.Max((nowMs - lastReportMs) / 1000.0, 0.05);
                            var spd = (received - lastReportBytes) / dt;
                            ReportProgress(item.Id, received, totalBytes, spd);
                            lastReportMs = nowMs;
                            lastReportBytes = received;
                        }

                        if (attempt < 3 && sw.Elapsed.TotalSeconds >= 8.0 && received / sw.Elapsed.TotalSeconds < SlowEvictSpeedThresholdBps)
                        {
                            evictAsSlow = true;
                            break;
                        }
                    }
                }

                if (evictAsSlow)
                {
                    continue;
                }

                if (expectedTotalBytes > 0 && received != expectedTotalBytes)
                {
                    throw new IOException($"单流下载不完整：期望 {expectedTotalBytes} 字节，实际 {received} 字节");
                }

                ReportProgress(item.Id, received, totalBytes, received / Math.Max(sw.Elapsed.TotalSeconds, 0.01));
                return;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private async Task RunProgressReporterAsync(
        int itemId,
        Func<long> getDownloadedBytes,
        long totalBytes,
        CancellationToken cancellationToken)
    {
        var samples = new Queue<(long Ms, long Bytes)>();
        var sw = Stopwatch.StartNew();
        samples.Enqueue((0, 0));

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(ProgressReportInterval, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            var nowMs = sw.ElapsedMilliseconds;
            var currentBytes = getDownloadedBytes();
            samples.Enqueue((nowMs, currentBytes));

            // 保留最近 1.5 秒的滑动窗口，平滑报告真实吞吐
            while (samples.Count > 2 && nowMs - samples.Peek().Ms > 1500)
            {
                samples.Dequeue();
            }

            var first = samples.Peek();
            var dt = Math.Max((nowMs - first.Ms) / 1000.0, 0.1);
            var speed = Math.Max(0, (currentBytes - first.Bytes) / dt);
            ReportProgress(itemId, currentBytes, totalBytes, speed);
        }
    }

    private void ReportProgress(int itemId, long downloadedBytes, long totalBytes, double speedBytesPerSecond)
    {
        OnProgress?.Invoke(new DownloadProgress
        {
            DownloadItemId = itemId,
            DownloadedBytes = downloadedBytes,
            TotalBytes = totalBytes,
            SpeedBytesPerSecond = speedBytesPerSecond
        });
    }

    private HttpClient CreateWorkerClient(DownloadRouteKind route)
    {
        var client = new HttpClient(CreateHttpHandler(route), disposeHandler: true)
        {
            Timeout = Timeout.InfiniteTimeSpan,
            DefaultRequestVersion = HttpVersion.Version11,
            DefaultVersionPolicy = HttpVersionPolicy.RequestVersionExact
        };

        if (!string.IsNullOrEmpty(_settings.ApacheUsername))
        {
            var credentials = Convert.ToBase64String(
                Encoding.UTF8.GetBytes($"{_settings.ApacheUsername}:{SettingsSecrets.ApachePassword(_settings)}"));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", credentials);
        }

        return client;
    }

    private SocketsHttpHandler CreateHttpHandler(DownloadRouteKind route)
    {
        return new SocketsHttpHandler
        {
            UseProxy = false,
            MaxConnectionsPerServer = 1,
            PooledConnectionLifetime = Timeout.InfiniteTimeSpan,
            PooledConnectionIdleTimeout = TimeSpan.FromMinutes(2),
            ConnectTimeout = ConnectTimeout,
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
                        connectCts.CancelAfter(ConnectTimeout);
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

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // 清理失败不影响主流程
        }
    }
}
