namespace DFApp.Web.Services.Media;

/// <summary>
/// ia 媒体溢出中转配置（对应 appsettings.json 的 MediaSpool 节）
/// </summary>
public class MediaSpoolOptions
{
    public const string SectionName = "MediaSpool";

    public bool Enabled { get; set; }

    public string Host { get; set; } = "ia.bdbfbp.top";

    public int Port { get; set; } = 28067;

    public string User { get; set; } = "dfappmedia";

    public string SshKeyPath { get; set; } = "/home/telegram/.ssh/id_ed25519_ia_media";

    public string KnownHostsPath { get; set; } = "/home/telegram/.ssh/known_hosts_ia_media";

    public string DownloadUrlPrefix { get; set; } = "https://downia.bdbfbp.top/telegram/";

    /// <summary>
    /// cc 磁盘可用空间低于该阈值（MB）时触发向 ia 溢出转存
    /// </summary>
    public double TriggerFreeSpaceMB { get; set; } = 5120;

    /// <summary>
    /// 单次 SSH 转存/删除超时时间（秒）
    /// </summary>
    public int TimeoutSeconds { get; set; } = 300;
}
