using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DFApp.Aria2.Notifications;
using DFApp.Media;
using DFApp.Web.Data;
using DFApp.Web.Data.Configuration;
using DFApp.Web.DTOs.Media;
using DFApp.Web.Hubs;
using DFApp.Web.Infrastructure;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DFApp.Aria2;

/// <summary>
/// Aria2 管理器，处理 WebSocket 通知和下载完成记录
/// </summary>
public class Aria2Manager
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<Aria2Manager> _logger;

    public Aria2Manager(
        IServiceScopeFactory scopeFactory,
        ILogger<Aria2Manager> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <summary>
    /// 处理 RPC 响应，区分通知和请求响应
    /// </summary>
    public async Task ProcessResponseAsync(ResponseBase? response)
    {
        if (response == null)
        {
            return;
        }

        if (string.IsNullOrEmpty(response.Id))
        {
            await ProcessNotificationAsync(response as Aria2Notification);
        }
    }

    /// <summary>
    /// 处理 WebSocket 通知事件
    /// </summary>
    public async Task ProcessNotificationAsync(Aria2Notification? notification)
    {
        if (notification == null)
        {
            return;
        }

        switch (notification.Method)
        {
            case Aria2Consts.OnDownloadStart:
                _logger.LogInformation("Aria2 通知: 下载开始");
                break;
            case Aria2Consts.OnDownloadPause:
                _logger.LogInformation("Aria2 通知: 下载暂停");
                break;
            case Aria2Consts.OnDownloadStop:
                _logger.LogInformation("Aria2 通知: 下载停止");
                break;
            case Aria2Consts.OnDownloadError:
                _logger.LogInformation("Aria2 通知: 下载错误");
                break;
            case Aria2Consts.OnDownloadComplete:
            case Aria2Consts.OnBtDownloadComplete:
                await DownloadCompleteHandlerAsync(notification.Params);
                break;
            default:
                _logger.LogInformation("Aria2 通知: 未知事件 {Method}", notification.Method);
                break;
        }
    }

    /// <summary>
    /// 下载完成处理：通过 HTTP RPC 调用 TellStatus 获取完整状态并存入数据库
    /// </summary>
    /// <param name="paramsItems">通知参数列表</param>
    private async Task DownloadCompleteHandlerAsync(List<ParamsItem> paramsItems)
    {
        foreach (var item in paramsItems)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var rpcClient = scope.ServiceProvider.GetRequiredService<Aria2RpcClient>();

                var taskDto = await rpcClient.TellStatusAsync(item.GID);

                _logger.LogInformation("=== 保存 TellStatus 结果到数据库 ===");
                _logger.LogInformation("GID: {Gid}", taskDto.Gid);
                _logger.LogInformation("Dir: {Dir}", taskDto.Dir);
                _logger.LogInformation("Status: {Status}", taskDto.Status);
                _logger.LogInformation("TotalLength: {TotalLength}", taskDto.TotalLength);
                _logger.LogInformation("CompletedLength: {CompletedLength}", taskDto.CompletedLength);

                await SaveTellStatusResultFromDtoAsync(scope, taskDto);

                _logger.LogInformation("=== TellStatus 结果保存完成 ===");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "处理下载完成通知失败，GID: {Gid}", item.GID);
            }
        }
    }

    /// <summary>
    /// 从 Aria2TaskDto 保存 TellStatus 结果到数据库
    /// </summary>
    /// <param name="scope">已创建的服务作用域</param>
    /// <param name="taskDto">任务状态 DTO</param>
    private async Task SaveTellStatusResultFromDtoAsync(IServiceScope scope, Aria2TaskDto taskDto)
    {
        var resultRepository = scope.ServiceProvider.GetRequiredService<ISqlSugarRepository<Response.TellStatus.TellStatusResult, long>>();
        var filesItemRepository = scope.ServiceProvider.GetRequiredService<ISqlSugarRepository<Response.TellStatus.FilesItem, int>>();
        var urisItemRepository = scope.ServiceProvider.GetRequiredService<ISqlSugarRepository<Response.TellStatus.UrisItem, short>>();

        var tellStatusResult = new Response.TellStatus.TellStatusResult
        {
            GID = taskDto.Gid,
            Status = taskDto.Status,
            TotalLength = taskDto.TotalLength,
            CompletedLength = taskDto.CompletedLength,
            UploadLength = taskDto.UploadedLength,
            DownloadSpeed = taskDto.DownloadSpeed,
            UploadSpeed = taskDto.UploadSpeed,
            Connections = taskDto.Connections,
            Dir = taskDto.Dir,
            ErrorCode = taskDto.ErrorCode,
            ErrorMessage = taskDto.ErrorMessage
        };

        // 提前判断是否已记录过同一 GID，避免 BT 任务在 OnBtDownloadComplete 与做种结束 OnDownloadComplete 时重复推送
        var alreadyRecorded = !string.IsNullOrWhiteSpace(taskDto.Gid) &&
                              await resultRepository.AnyAsync(x => x.GID == taskDto.Gid);

        // 保存主记录
        tellStatusResult.Id = await resultRepository.InsertReturnIdAsync(tellStatusResult);

        // 解析并保存文件列表
        var savedFiles = new List<Response.TellStatus.FilesItem>();
        if (taskDto.Files != null)
        {
            int fileIndex = 0;
            foreach (var fileDto in taskDto.Files)
            {
                var filesItem = new Response.TellStatus.FilesItem
                {
                    ResultId = tellStatusResult.Id,
                    Index = long.TryParse(fileDto.Index, out var idx) ? idx : fileIndex,
                    Path = fileDto.Path,
                    Length = fileDto.Length,
                    CompletedLength = fileDto.CompletedLength,
                    Selected = fileDto.Selected
                };

                filesItem.Id = (int)await filesItemRepository.InsertReturnIdAsync(filesItem);
                savedFiles.Add(filesItem);

                _logger.LogInformation("  文件[{Index}]: {Path}, 长度: {Length}, 已完成: {CompletedLength}",
                    filesItem.Index, filesItem.Path, filesItem.Length, filesItem.CompletedLength);

                // 解析并保存 URI 列表
                if (fileDto.Uris != null)
                {
                    foreach (var uriDto in fileDto.Uris)
                    {
                        var urisItem = new Response.TellStatus.UrisItem
                        {
                            FilesItemId = filesItem.Id,
                            Uri = uriDto.Uri,
                            Status = uriDto.Status
                        };

                        await urisItemRepository.InsertAsync(urisItem);
                    }
                }

                fileIndex++;
            }
        }

        // 向 Downloader 子程序推送下载完成通知（同一 GID 已推送过则跳过，保留 cc 文件继续做种）
        if (alreadyRecorded)
        {
            _logger.LogInformation("Aria2 任务 GID {Gid} 已记录，跳过重复推送下载完成通知", taskDto.Gid);
        }
        else
        {
            await NotifyDownloaderAsync(scope, taskDto, savedFiles);
        }
    }

    /// <summary>
    /// 判断 Aria2 文件项是否应跳过不推送（未选中、空文件、磁力元数据或 .torrent 文件）
    /// </summary>
    public static bool ShouldSkipFile(Response.TellStatus.FilesItem file)
    {
        if (file.Selected != true || (file.Length ?? 0) <= 0 || string.IsNullOrWhiteSpace(file.Path))
        {
            return true;
        }

        if (file.Path.StartsWith("[METADATA]", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return file.Path.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 根据 Apache 下载前缀与本地根目录替换前缀构造 URL 编码后的下载链接
    /// </summary>
    public static string? BuildDownloadUrl(string urlPrefix, string replacePrefix, string filePath)
    {
        if (string.IsNullOrWhiteSpace(urlPrefix) || string.IsNullOrWhiteSpace(filePath))
        {
            return null;
        }

        var normalizedPath = filePath.Replace('\\', '/');
        string relativePath;

        if (!string.IsNullOrWhiteSpace(replacePrefix))
        {
            var normalizedReplace = replacePrefix.Replace('\\', '/').TrimEnd('/') + "/";
            if (!normalizedPath.StartsWith(normalizedReplace, StringComparison.Ordinal))
            {
                return null;
            }

            relativePath = normalizedPath[normalizedReplace.Length..];
        }
        else
        {
            relativePath = Path.GetFileName(normalizedPath);
        }

        var segments = relativePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0 || segments.Any(seg => seg is "." or ".."))
        {
            return null;
        }

        var encodedRelative = string.Join("/", segments.Select(Uri.EscapeDataString));
        return $"{urlPrefix.TrimEnd('/')}/{encodedRelative}";
    }

    /// <summary>
    /// 按文件名扩展名推断 MIME 类型，便于下载器统计视频数量与生成缩略图
    /// </summary>
    public static string InferMimeType(string fileName)
    {
        return Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".mp4" => "video/mp4",
            ".mkv" => "video/x-matroska",
            ".avi" => "video/x-msvideo",
            ".mov" => "video/quicktime",
            ".webm" => "video/webm",
            ".ts" => "video/mp2t",
            ".m4v" => "video/x-m4v",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            _ => "application/octet-stream"
        };
    }

    /// <summary>
    /// 向 Downloader 子程序逐文件推送 Aria2 下载完成通知（下载器不会删除 Aria2 远程文件，保留 cc 做种）
    /// </summary>
    private async Task NotifyDownloaderAsync(
        IServiceScope scope,
        Aria2TaskDto taskDto,
        List<Response.TellStatus.FilesItem> savedFiles)
    {
        try
        {
            var configurationInfoRepository = scope.ServiceProvider.GetRequiredService<IConfigurationInfoRepository>();
            var urlPrefix = await TryGetConfigValueAsync(
                configurationInfoRepository, "Aria2BtDownloadUrlPrefix", "DFApp.Aria2.Aria2Service");
            if (string.IsNullOrWhiteSpace(urlPrefix))
            {
                urlPrefix = await TryGetConfigValueAsync(
                    configurationInfoRepository, "Aria2ApachePathPrefix", MediaBackgroudConst.ModuleName);
            }

            if (string.IsNullOrWhiteSpace(urlPrefix))
            {
                _logger.LogWarning("未配置 Aria2BtDownloadUrlPrefix 或 Aria2ApachePathPrefix，跳过推送 Aria2 下载完成通知（GID: {Gid}）", taskDto.Gid);
                return;
            }

            var replacePrefix = await TryGetConfigValueAsync(
                configurationInfoRepository, "replaceString", "DFApp.Aria2.Aria2Service") ?? string.Empty;

            var hubContext = scope.ServiceProvider.GetRequiredService<IHubContext<DownloadNotificationHub>>();
            var torrentName = !string.IsNullOrWhiteSpace(taskDto.BtName)
                ? taskDto.BtName
                : Path.GetFileName((taskDto.Dir ?? string.Empty).TrimEnd('/', '\\'));
            var pushedCount = 0;

            foreach (var filesItem in savedFiles)
            {
                if (ShouldSkipFile(filesItem))
                {
                    continue;
                }

                var downloadUrl = BuildDownloadUrl(urlPrefix, replacePrefix, filesItem.Path!);
                if (string.IsNullOrEmpty(downloadUrl))
                {
                    _logger.LogWarning("Aria2 文件路径不在 Apache 暴露前缀内，跳过推送: {Path}", filesItem.Path);
                    continue;
                }

                var fileName = Path.GetFileName(filesItem.Path!.Replace('\\', '/'));
                var notification = new Aria2DownloadNotificationDto
                {
                    FileName = fileName,
                    // 多文件 BT 必须使用单文件长度，避免下载器完整性校验失败
                    FileSize = filesItem.Length ?? 0,
                    MimeType = InferMimeType(fileName),
                    DownloadUrl = downloadUrl,
                    SourceType = "Aria2",
                    SourceId = filesItem.Id,
                    Gid = taskDto.Gid,
                    TorrentName = torrentName,
                    CompletedAt = DateTime.UtcNow
                };

                await hubContext.Clients.Group("DownloadNotify")
                    .SendAsync("DownloadCompleted", notification);
                pushedCount++;
            }

            _logger.LogInformation("已推送 Aria2 下载完成通知到 Downloader：GID {Gid}，共推送 {Count} 个文件", taskDto.Gid, pushedCount);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "推送 Aria2 下载完成通知失败，不影响主流程");
        }
    }

    private static async Task<string?> TryGetConfigValueAsync(
        IConfigurationInfoRepository repository,
        string configurationName,
        string moduleName)
    {
        try
        {
            return await repository.GetConfigurationInfoValue(configurationName, moduleName);
        }
        catch (BusinessException)
        {
            return null;
        }
    }
}
