namespace DFApp.Downloader.Core.Configuration;

/// <summary>
/// 下载器配置模型
/// </summary>
public class DownloaderSettings
{
    /// <summary>DFApp 后端地址</summary>
    public string DfAppUrl { get; set; } = "http://localhost:44369";

    /// <summary>DFApp 登录用户名</summary>
    public string DfAppUsername { get; set; } = string.Empty;

    /// <summary>DFApp 登录密码</summary>
    public string DfAppPassword { get; set; } = string.Empty;

    /// <summary>Apache Basic Auth 用户名</summary>
    public string ApacheUsername { get; set; } = string.Empty;

    /// <summary>Apache Basic Auth 密码</summary>
    public string ApachePassword { get; set; } = string.Empty;

    /// <summary>文件下载保存路径</summary>
    public string DownloadPath { get; set; } = @"%USERPROFILE%\Downloads\DFApp";

    /// <summary>最大并发下载数</summary>
    public int MaxConcurrentDownloads { get; set; } = 3;

    /// <summary>每个文件最大分片数</summary>
    public int MaxSegmentsPerFile { get; set; } = 4;

    /// <summary>分片大小（字节）</summary>
    public long SegmentSize { get; set; } = 4 * 1024 * 1024; // 4MB

    /// <summary>Web 管理界面端口</summary>
    public int WebServerPort { get; set; } = 9550;

    /// <summary>
    /// Web 管理界面绑定地址，默认仅回环（127.0.0.1）。
    /// 需要局域网访问时显式配置为 0.0.0.0（Web 界面已启用账号密码登录）
    /// </summary>
    public string WebServerBind { get; set; } = "127.0.0.1";

    /// <summary>
    /// 管理令牌（兼容性凭据）：供脚本/程序化调用携带 X-Management-Token 请求头访问 API；
    /// Web 界面使用账号密码登录，无需配置此令牌
    /// </summary>
    public string ManagementToken { get; set; } = string.Empty;

    /// <summary>是否开机自启</summary>
    public bool AutoStart { get; set; } = false;

    /// <summary>启动并登录成功后自动补漏同步：拉取服务器已下载完成但本地缺失的媒体</summary>
    public bool SyncMissedOnStartup { get; set; } = true;

    /// <summary>下载请求优先使用 IPv4（规避部分网络下 CDN IPv6 超时）</summary>
    public bool PreferIPv4 { get; set; } = true;

    /// <summary>启用直连源站与 CDN 线路之间的故障/卡死自动切换</summary>
    public bool EnableRouteFailover { get; set; } = true;

    /// <summary>启用双线并行下载：不同并发文件同时分配给直连源站与 Cloudflare（单路异常时自动冷却 15 分钟）</summary>
    public bool EnableDualRouteParallel { get; set; } = true;

    /// <summary>启用晚高峰静默时段：静默期内仅接收新任务入队，不下载文件</summary>
    public bool EnableQuietHours { get; set; } = false;

    /// <summary>静默时段开始时间（本机时区 HH:mm，含该分钟）</summary>
    public string QuietHoursStart { get; set; } = "18:00";

    /// <summary>静默时段结束时间（本机时区 HH:mm，含该分钟；支持跨午夜如 22:00-02:00）</summary>
    public string QuietHoursEnd { get; set; } = "23:59";

    /// <summary>域名到直连源站 IPv4 的映射表（保留 TLS SNI，实现直连源站校验与故障回退）</summary>
    public Dictionary<string, string> DirectHostOverrides { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 直连源站（Direct）Socket 标记的 IPv4 DSCP 值（0-63，如 48 即 CS6，用于命中路由器 TPROXY 旁路规则；
    /// null 或 0 表示不标记）
    /// </summary>
    public int? DirectSocketDscp { get; set; }
}
