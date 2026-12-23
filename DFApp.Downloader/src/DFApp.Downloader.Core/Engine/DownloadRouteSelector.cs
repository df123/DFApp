using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using DFApp.Downloader.Core.Configuration;
using Microsoft.Extensions.Logging;

namespace DFApp.Downloader.Core.Engine;

/// <summary>
/// 下载线路类型
/// </summary>
public enum DownloadRouteKind
{
    /// <summary>直连源站 IPv4</summary>
    Direct,

    /// <summary>默认 DNS / CDN 线路</summary>
    Cdn
}

/// <summary>
/// 域名线路状态快照
/// </summary>
public record HostRouteStatus(
    string Host,
    string DirectIp,
    string ActiveRoute,
    int DirectFailures,
    int CdnFailures,
    DateTime? LastSwitchedAtUtc,
    string? LastReason);

/// <summary>
/// 下载线路择优与故障切换调度器：
/// 为配置了直连源站 IPv4 的域名在 Direct（直连）与 Cdn（DNS/CDN）之间自动切换。
/// </summary>
public class DownloadRouteSelector
{
    private static readonly TimeSpan DirectProbeCooldown = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan MinSwitchInterval = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(3);

    private readonly DownloaderSettings _settings;
    private readonly ILogger<DownloadRouteSelector> _logger;
    private readonly ConcurrentDictionary<string, RouteState> _states = new(StringComparer.OrdinalIgnoreCase);

    private sealed class RouteState
    {
        public readonly object SyncRoot = new();
        public DownloadRouteKind ActiveRoute = DownloadRouteKind.Direct;
        public int DirectFailures;
        public int CdnFailures;
        public DateTime? LastSwitchedAtUtc;
        public string? LastReason;
        public DateTime NextDirectProbeAtUtc = DateTime.MinValue;
    }

    public DownloadRouteSelector(DownloaderSettings settings, ILogger<DownloadRouteSelector> logger)
    {
        _settings = settings;
        _logger = logger;
    }

    /// <summary>
    /// 判断指定主机名是否配置了合法的直连源站 IPv4
    /// </summary>
    public bool TryGetDirectIp(string host, out IPAddress ip)
    {
        ip = IPAddress.None;
        if (string.IsNullOrWhiteSpace(host) || _settings.DirectHostOverrides == null)
        {
            return false;
        }

        foreach (var kv in _settings.DirectHostOverrides)
        {
            if (string.Equals(kv.Key.Trim(), host.Trim(), StringComparison.OrdinalIgnoreCase) &&
                IPAddress.TryParse(kv.Value?.Trim(), out var parsed) &&
                parsed.AddressFamily == AddressFamily.InterNetwork)
            {
                ip = parsed;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 为即将开始的下载选择线路；若当前处于 CDN 且超过冷却期，尝试快速探测直连源站是否恢复
    /// </summary>
    public async Task<DownloadRouteKind> SelectRouteForDownloadAsync(Uri uri, CancellationToken cancellationToken)
    {
        var host = uri.Host;
        if (!TryGetDirectIp(host, out var directIp))
        {
            return DownloadRouteKind.Cdn;
        }

        var state = _states.GetOrAdd(host, _ => new RouteState());
        if (!_settings.EnableRouteFailover)
        {
            lock (state.SyncRoot)
            {
                return state.ActiveRoute;
            }
        }

        bool shouldProbeDirect = false;
        lock (state.SyncRoot)
        {
            if (state.ActiveRoute == DownloadRouteKind.Direct)
            {
                return DownloadRouteKind.Direct;
            }

            if (DateTime.UtcNow >= state.NextDirectProbeAtUtc)
            {
                // 抢先推迟下一次探测时间，避免并发任务重复探测
                state.NextDirectProbeAtUtc = DateTime.UtcNow + DirectProbeCooldown;
                shouldProbeDirect = true;
            }
        }

        if (shouldProbeDirect)
        {
            var port = uri.Port > 0 ? uri.Port : (string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase) ? 443 : 80);
            if (await ProbeTcpAsync(directIp, port, cancellationToken))
            {
                lock (state.SyncRoot)
                {
                    if (state.ActiveRoute == DownloadRouteKind.Cdn)
                    {
                        state.ActiveRoute = DownloadRouteKind.Direct;
                        state.LastSwitchedAtUtc = DateTime.UtcNow;
                        state.LastReason = "直连源站探测恢复";
                        _logger.LogInformation("下载线路自动切回 Direct：{Host}（{Ip}:{Port} 探测可达）", host, directIp, port);
                    }
                }
                return DownloadRouteKind.Direct;
            }

            _logger.LogInformation("直连源站探测未通，继续使用 Cdn：{Host}（{Ip}:{Port}）", host, directIp, port);
        }

        return DownloadRouteKind.Cdn;
    }

    /// <summary>
    /// 上报下载成功，清零当前线路的连续失败计数
    /// </summary>
    public void ReportRouteSuccess(string downloadUrl, DownloadRouteKind usedRoute)
    {
        if (!Uri.TryCreate(downloadUrl, UriKind.Absolute, out var uri) || !TryGetDirectIp(uri.Host, out _))
        {
            return;
        }

        var state = _states.GetOrAdd(uri.Host, _ => new RouteState());
        lock (state.SyncRoot)
        {
            if (usedRoute == DownloadRouteKind.Direct)
            {
                state.DirectFailures = 0;
            }
            else
            {
                state.CdnFailures = 0;
            }
        }
    }

    /// <summary>
    /// 上报下载失败或卡死，仅当失败任务所用线路仍为当前活跃线路且超过防抖间隔时才切换，
    /// 避免并发任务同秒先后报错导致 Direct ↔ Cdn 乒乓抖动
    /// </summary>
    public void ReportRouteIssue(string downloadUrl, DownloadRouteKind failedRoute, string reason)
    {
        if (!_settings.EnableRouteFailover ||
            !Uri.TryCreate(downloadUrl, UriKind.Absolute, out var uri) ||
            !TryGetDirectIp(uri.Host, out _))
        {
            return;
        }

        var state = _states.GetOrAdd(uri.Host, _ => new RouteState());
        lock (state.SyncRoot)
        {
            if (state.ActiveRoute != failedRoute)
            {
                _logger.LogInformation("忽略过期线路告警：{Host} 任务线路={FailedRoute} 当前活跃={ActiveRoute}（原因：{Reason}）",
                    uri.Host, failedRoute, state.ActiveRoute, reason);
                return;
            }

            if (failedRoute == DownloadRouteKind.Direct)
            {
                state.DirectFailures++;
            }
            else
            {
                state.CdnFailures++;
            }

            var now = DateTime.UtcNow;
            if (state.LastSwitchedAtUtc.HasValue && (now - state.LastSwitchedAtUtc.Value) < MinSwitchInterval)
            {
                _logger.LogInformation("线路切换防抖中（距上次 {Seconds:F0}s）：{Host} 保持 {ActiveRoute}（原因：{Reason}）",
                    (now - state.LastSwitchedAtUtc.Value).TotalSeconds, uri.Host, state.ActiveRoute, reason);
                return;
            }

            var previous = state.ActiveRoute;
            if (previous == DownloadRouteKind.Direct)
            {
                state.ActiveRoute = DownloadRouteKind.Cdn;
                state.NextDirectProbeAtUtc = now + DirectProbeCooldown;
            }
            else
            {
                state.ActiveRoute = DownloadRouteKind.Direct;
            }

            state.LastSwitchedAtUtc = now;
            state.LastReason = reason;
            _logger.LogWarning("下载线路自动切换：{Host} {Prev} -> {Next}（原因：{Reason}）",
                uri.Host, previous, state.ActiveRoute, reason);
        }
    }

    /// <summary>
    /// 手动切换指定域名的活跃线路（targetRoute 为 null 时翻转当前路线）
    /// </summary>
    public HostRouteStatus? SwitchRoute(string host, DownloadRouteKind? targetRoute, string reason)
    {
        if (!TryGetDirectIp(host, out var directIp))
        {
            return null;
        }

        var normalizedHost = _settings.DirectHostOverrides.Keys
            .First(k => string.Equals(k.Trim(), host.Trim(), StringComparison.OrdinalIgnoreCase))
            .Trim();
        var state = _states.GetOrAdd(normalizedHost, _ => new RouteState());
        lock (state.SyncRoot)
        {
            var previous = state.ActiveRoute;
            state.ActiveRoute = targetRoute ?? (previous == DownloadRouteKind.Direct ? DownloadRouteKind.Cdn : DownloadRouteKind.Direct);
            state.LastSwitchedAtUtc = DateTime.UtcNow;
            state.LastReason = reason;
            state.NextDirectProbeAtUtc = state.ActiveRoute == DownloadRouteKind.Cdn
                ? DateTime.UtcNow + DirectProbeCooldown
                : DateTime.MinValue;

            _logger.LogInformation("下载线路手动切换：{Host} {Prev} -> {Next}（原因：{Reason}）",
                normalizedHost, previous, state.ActiveRoute, reason);

            return new HostRouteStatus(
                normalizedHost,
                directIp.ToString(),
                state.ActiveRoute.ToString(),
                state.DirectFailures,
                state.CdnFailures,
                state.LastSwitchedAtUtc,
                state.LastReason);
        }
    }

    /// <summary>
    /// 获取全部已配置双路映射域名的状态快照
    /// </summary>
    public List<HostRouteStatus> GetStatuses()
    {
        var result = new List<HostRouteStatus>();
        if (_settings.DirectHostOverrides == null)
        {
            return result;
        }

        foreach (var kv in _settings.DirectHostOverrides.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
        {
            var host = kv.Key.Trim();
            if (string.IsNullOrWhiteSpace(host) ||
                !IPAddress.TryParse(kv.Value?.Trim(), out var ip) ||
                ip.AddressFamily != AddressFamily.InterNetwork)
            {
                continue;
            }

            var state = _states.GetOrAdd(host, _ => new RouteState());
            lock (state.SyncRoot)
            {
                result.Add(new HostRouteStatus(
                    host,
                    ip.ToString(),
                    state.ActiveRoute.ToString(),
                    state.DirectFailures,
                    state.CdnFailures,
                    state.LastSwitchedAtUtc,
                    state.LastReason));
            }
        }

        return result;
    }

    /// <summary>
    /// 为直连源站 IPv4 Socket 应用 DSCP 标记（如 CS6=48），绕过路由器透明代理避免域名嗅探回落至 CDN
    /// </summary>
    internal void ApplyDirectSocketOptions(Socket socket)
    {
        var dscp = _settings.DirectSocketDscp;
        if (dscp is not (> 0 and <= 63) || socket.AddressFamily != AddressFamily.InterNetwork)
        {
            return;
        }

        try
        {
            socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.TypeOfService, dscp.Value << 2);
        }
        catch (SocketException ex)
        {
            _logger.LogWarning(ex, "设置直连 Socket DSCP({Dscp}) 失败", dscp.Value);
        }
    }

    private async Task<bool> ProbeTcpAsync(IPAddress ip, int port, CancellationToken cancellationToken)
    {
        using var socket = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        ApplyDirectSocketOptions(socket);
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(ProbeTimeout);
        try
        {
            await socket.ConnectAsync(ip, port, timeoutCts.Token);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
