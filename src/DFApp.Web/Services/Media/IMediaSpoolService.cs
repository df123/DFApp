using System.Threading;
using System.Threading.Tasks;

namespace DFApp.Web.Services.Media;

/// <summary>
/// 远端媒体溢出中转服务接口
/// </summary>
public interface IMediaSpoolService
{
    bool IsEnabled { get; }

    double TriggerFreeSpaceMB { get; }

    string DownloadUrlPrefix { get; }

    /// <summary>
    /// 将本地文件流式上传到远端中转节点；失败或配额已满时返回 null
    /// </summary>
    Task<string?> TryOffloadAsync(string localFilePath, string relativePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// 删除远端中转节点上的文件（接受 ia:// 路径或相对路径）
    /// </summary>
    Task<bool> DeleteAsync(string remoteOrRelativePath, CancellationToken cancellationToken = default);
}
