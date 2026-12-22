using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using DFApp.Media;
using DFApp.Web.Data;
using DFApp.Web.DTOs.Media;
using DFApp.Web.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Logging;
using MediaInfoService = DFApp.Web.Services.Media.MediaInfoService;
using DFApp.Web.Infrastructure;

namespace DFApp.Web.Controllers;

/// <summary>
/// 媒体信息控制器，提供媒体信息的增删改查、文件下载及自定义查询功能
/// </summary>
[ApiController]
[Route("api/app/media-info")]
[Authorize]
public class MediaInfoController : DFAppControllerBase
{
    private readonly MediaInfoService _mediaInfoService;
    private readonly FileExtensionContentTypeProvider _typeProvider;
    private readonly ILogger<MediaInfoController> _logger;

    /// <summary>
    /// 构造函数
    /// </summary>
    /// <param name="mediaInfoService">媒体信息服务</param>
    /// <param name="logger">日志</param>
    /// <param name="currentUser">当前用户</param>
    /// <param name="permissionChecker">权限检查器</param>
    public MediaInfoController(
        MediaInfoService mediaInfoService,
        ILogger<MediaInfoController> logger,
        ICurrentUser currentUser,
        IPermissionChecker permissionChecker)
        : base(currentUser, permissionChecker)
    {
        _mediaInfoService = mediaInfoService;
        _logger = logger;
        _typeProvider = new FileExtensionContentTypeProvider();
        _typeProvider.Mappings[".iso"] = "application/octet-stream";
    }

    /// <summary>
    /// 获取媒体信息列表
    /// </summary>
    [HttpGet]
    [Permission(DFAppPermissions.Medias.Default)]
    public async Task<IActionResult> GetListAsync()
    {
        var result = await _mediaInfoService.GetListAsync();
        return Success(result);
    }

    /// <summary>
    /// 根据ID获取媒体信息详情
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(DFAppPermissions.Medias.Default)]
    public async Task<IActionResult> GetAsync([FromRoute] long id)
    {
        var result = await _mediaInfoService.GetAsync(id);
        return Success(result);
    }

    /// <summary>
    /// 根据过滤条件分页获取媒体信息列表
    /// </summary>
    /// <param name="filter">过滤关键字</param>
    /// <param name="pageIndex">页码（从 1 开始）</param>
    /// <param name="pageSize">每页大小</param>
    [HttpGet("paged")]
    [Permission(DFAppPermissions.Medias.Default)]
    public async Task<IActionResult> GetFilteredPagedListAsync(
        [FromQuery] string? filter,
        [FromQuery] int pageIndex = 1,
        [FromQuery] int pageSize = 10)
    {
        var (items, totalCount) = await _mediaInfoService.GetFilteredPagedListAsync(filter, pageIndex, pageSize);
        return Success(new { Items = items, TotalCount = totalCount });
    }

    /// <summary>
    /// 获取已下载完成的媒体列表（供下载器补漏同步，返回含下载外链的下载通知格式）。
    /// 返回全部 IsDownloadCompleted=true && IsExternalLinkGenerated=false 的记录（分页）。
    /// </summary>
    /// <param name="pageIndex">页码（从 1 开始）</param>
    /// <param name="pageSize">每页大小</param>
    [HttpGet("completed")]
    [Permission(DFAppPermissions.Medias.Download)]
    public async Task<IActionResult> GetDownloadCompletedAsync([FromQuery] int pageIndex = 1, [FromQuery] int pageSize = 100)
    {
        var (items, totalCount) = await _mediaInfoService.GetDownloadCompletedAsync(pageIndex, pageSize);
        return Success(new { Items = items, TotalCount = totalCount });
    }

    /// <summary>
    /// 标记指定媒体的外链已生成（下载器取回本地后回写）
    /// </summary>
    /// <param name="id">MediaInfo 主键 Id</param>
    [HttpPost("{id:long}/mark-external-link-generated")]
    [Permission(DFAppPermissions.Medias.Download)]
    public async Task<IActionResult> MarkExternalLinkGeneratedAsync([FromRoute] long id)
    {
        var ok = await _mediaInfoService.MarkExternalLinkGeneratedAsync(id);
        return ok ? Success() : Fail("媒体记录不存在");
    }

    /// <summary>
    /// 仅删除指定媒体的物理文件（不删 DB 记录、不改字段）。
    /// 下载器取回本地后调用，释放远程服务器存储空间。
    /// </summary>
    /// <param name="id">MediaInfo 主键 Id</param>
    [HttpDelete("{id:long}/file")]
    [Permission(DFAppPermissions.Medias.Download)]
    public async Task<IActionResult> DeletePhysicalFileAsync([FromRoute] long id)
    {
        var ok = await _mediaInfoService.DeletePhysicalFileAsync(id);
        return ok ? Success() : Fail("媒体记录不存在");
    }

    /// <summary>
    /// 一键清理：删除已标记取回（IsExternalLinkGenerated=true）但服务器仍保留的媒体文件。
    /// 跳过仍被有效（未移除）外链引用的媒体。
    /// </summary>
    [HttpPost("cleanup-retrieved-files")]
    [Permission(DFAppPermissions.Medias.Delete)]
    public async Task<IActionResult> CleanupRetrievedFilesAsync()
    {
        var (deleted, skipped, noFile) = await _mediaInfoService.CleanupRetrievedFilesAsync();
        return Success(new { Deleted = deleted, Skipped = skipped, NoFile = noFile });
    }

    /// <summary>
    /// 创建媒体信息
    /// </summary>
    [HttpPost]
    [Permission(DFAppPermissions.Medias.Create)]
    public async Task<IActionResult> CreateAsync([FromBody] CreateUpdateMediaInfoDto input)
    {
        var result = await _mediaInfoService.CreateAsync(input);
        return Success(result);
    }

    /// <summary>
    /// 更新媒体信息
    /// </summary>
    [HttpPut("{id:long}")]
    [Permission(DFAppPermissions.Medias.Edit)]
    public async Task<IActionResult> UpdateAsync([FromRoute] long id, [FromBody] CreateUpdateMediaInfoDto input)
    {
        var result = await _mediaInfoService.UpdateAsync(id, input);
        return Success(result);
    }

    /// <summary>
    /// 删除媒体信息
    /// </summary>
    [HttpDelete("{id:long}")]
    [Permission(DFAppPermissions.Medias.Delete)]
    public async Task<IActionResult> DeleteAsync([FromRoute] long id)
    {
        await _mediaInfoService.DeleteAsync(id);
        return Success();
    }

    /// <summary>
    /// 获取图表数据（按聊天标题分组统计）
    /// </summary>
    [HttpGet("chart-data")]
    [Permission(DFAppPermissions.Medias.Default)]
    public async Task<IActionResult> GetChartDataAsync()
    {
        var result = await _mediaInfoService.GetChartDataAsync();
        return Success(result);
    }

    /// <summary>
    /// 删除无效的媒体项（未下载完成且创建时间超过 1 分钟）
    /// </summary>
    [HttpDelete("invalid")]
    [Permission(DFAppPermissions.Medias.Delete)]
    public async Task<IActionResult> DeleteInvalidItemsAsync()
    {
        await _mediaInfoService.DeleteInvalidItemsAsync();
        return Success();
    }

    /// <summary>
    /// 下载媒体文件
    /// 根据媒体记录 ID 返回文件流，同时更新修改时间以记录下载行为
    /// </summary>
    /// <param name="id">媒体记录 ID</param>
    [HttpGet("download")]
    [Permission(DFAppPermissions.Medias.Download)]
    public async Task<IActionResult> DownloadAsync([FromQuery] long id)
    {
        var dto = await _mediaInfoService.GetAsync(id);
        if (dto == null)
        {
            ThrowBusinessException("媒体记录不存在");
            return Fail("媒体记录不存在");
        }

        if (string.IsNullOrWhiteSpace(dto.SavePath))
        {
            ThrowBusinessException("媒体文件路径为空");
            return Fail("媒体文件路径为空");
        }

        if (Services.Media.MediaStorageHelper.IsRemotePath(dto.SavePath))
        {
            var remoteUrl = _mediaInfoService.ResolveRemoteDownloadUrl(dto.SavePath);
            if (string.IsNullOrWhiteSpace(remoteUrl))
            {
                ThrowBusinessException("远端媒体下载地址未配置");
                return Fail("远端媒体下载地址未配置");
            }

            return Redirect(remoteUrl);
        }

        // 纵深防御：存储记录中的路径必须解析在媒体根目录（SaveDrive 配置）内，
        // 防止被污染的记录借下载接口读取服务器任意文件
        string filePath;
        try
        {
            filePath = await _mediaInfoService.ResolveMediaFilePathAsync(dto.SavePath);
        }
        catch (BusinessException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "解析媒体文件路径失败: {SavePath}", dto.SavePath);
            ThrowBusinessException("媒体文件路径非法");
            return Fail("媒体文件路径非法");
        }

        if (!_typeProvider.TryGetContentType(dto.SavePath, out var contentType) || string.IsNullOrWhiteSpace(contentType))
        {
            contentType = "application/octet-stream";
        }

        var fileDownloadName = Path.GetFileName(dto.SavePath);

        var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, true);
        var fileStreamResult = new FileStreamResult(fs, contentType)
        {
            FileDownloadName = fileDownloadName,
            EnableRangeProcessing = true
        };

        // 将 MediaInfoDto 映射为 CreateUpdateMediaInfoDto 并更新，以记录下载行为（更新 LastModificationTime）
        var updateDto = new CreateUpdateMediaInfoDto
        {
            MediaId = long.Parse(dto.MediaId),
            ChatId = dto.ChatId,
            ChatTitle = dto.ChatTitle,
            Message = dto.Message,
            Size = dto.Size,
            SavePath = dto.SavePath,
            MD5 = dto.MD5,
            MimeType = dto.MimeType,
            IsExternalLinkGenerated = dto.IsExternalLinkGenerated
        };
        await _mediaInfoService.UpdateAsync(dto.Id, updateDto);

        return fileStreamResult;
    }
}
