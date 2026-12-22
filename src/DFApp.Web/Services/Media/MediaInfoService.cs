using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using DFApp.Media;
using DFApp.Web.Data;
using DFApp.Web.Data.Configuration;
using DFApp.Web.Infrastructure;
using DFApp.Web.Mapping;
using DFApp.Web.Permissions;
using SqlSugar;
using CreateUpdateMediaInfoDto = DFApp.Web.DTOs.Media.CreateUpdateMediaInfoDto;
using ChartDataDto = DFApp.Web.DTOs.Media.ChartDataDto;
using MediaInfoDto = DFApp.Web.DTOs.Media.MediaInfoDto;
using MediaDownloadNotificationDto = DFApp.Web.DTOs.Media.MediaDownloadNotificationDto;

namespace DFApp.Web.Services.Media;

/// <summary>
/// 媒体信息服务
/// </summary>
[OwnerCheckDisabledForSharedData]
public class MediaInfoService : CrudServiceBase<MediaInfo, long, MediaInfoDto, CreateUpdateMediaInfoDto, CreateUpdateMediaInfoDto>
{
    /// <summary>
    /// 媒体库由后台 Telegram 监听服务全局共享采集（CreatorId 为 null），
    /// 访问控制由 Controller 层 DFApp.Medias.* 权限保证
    /// </summary>
    protected override bool RequireOwnerCheck => false;

    private readonly MediaMapper _mapper = new();
    private readonly IConfigurationInfoRepository _configRepository;
    private readonly MediaRetrievalTracker _retrievalTracker;
    private readonly IMediaSpoolService _mediaSpoolService;
    private readonly ISqlSugarRepository<MediaExternalLink, long> _externalLinkRepository;
    private readonly ISqlSugarRepository<MediaExternalLinkMediaIds, long> _externalLinkMediaIdRepository;

    /// <summary>
    /// 构造函数
    /// </summary>
    public MediaInfoService(
        ICurrentUser currentUser,
        IPermissionChecker permissionChecker,
        ISqlSugarRepository<MediaInfo, long> repository,
        IConfigurationInfoRepository configRepository,
        MediaRetrievalTracker retrievalTracker,
        IMediaSpoolService mediaSpoolService,
        ISqlSugarRepository<MediaExternalLink, long> externalLinkRepository,
        ISqlSugarRepository<MediaExternalLinkMediaIds, long> externalLinkMediaIdRepository)
        : base(currentUser, permissionChecker, repository)
    {
        _configRepository = configRepository;
        _retrievalTracker = retrievalTracker;
        _mediaSpoolService = mediaSpoolService;
        _externalLinkRepository = externalLinkRepository;
        _externalLinkMediaIdRepository = externalLinkMediaIdRepository;
    }

    /// <summary>
    /// 根据过滤条件分页查询
    /// </summary>
    /// <param name="filter">过滤关键字</param>
    /// <param name="pageIndex">页码（从 1 开始）</param>
    /// <param name="pageSize">每页大小</param>
    /// <returns>分页结果</returns>
    public async Task<(List<MediaInfoDto> Items, int TotalCount)> GetFilteredPagedListAsync(string? filter, int pageIndex, int pageSize)
    {
        if (!string.IsNullOrWhiteSpace(filter))
        {
            Expression<Func<MediaInfo, bool>> filterExpression = x =>
                x.MediaId.ToString().Contains(filter)
                || x.ChatTitle.Contains(filter)
                || x.Message!.Contains(filter)
                || x.MimeType.Contains(filter);

            return await GetPagedListAsync(filterExpression, pageIndex, pageSize);
        }
        else
        {
            return await GetPagedListAsync(pageIndex, pageSize);
        }
    }

    /// <summary>
    /// 获取已下载完成且尚未取回本地的媒体列表（供下载器补漏同步），返回下载通知格式的数据。
    /// 返回 IsDownloadCompleted=true && IsExternalLinkGenerated=false 的全部记录。
    /// 不使用增量游标：目标集合本身是"已下载未取回"（下载器取回后即移出），
    /// 全量返回 + 下载器本地去重即可，游标会漏掉失败/删除造成的中间空洞。
    /// </summary>
    public async Task<(List<MediaDownloadNotificationDto> Items, int TotalCount)> GetDownloadCompletedAsync(int pageIndex, int pageSize)
    {
        var query = await ApplyOwnerFilterAsync(Repository.GetQueryable());
        query = query.Where(x => x.IsDownloadCompleted && !x.IsExternalLinkGenerated);
        RefAsync<int> totalCount = 0;
        var entities = await query
            .OrderBy(x => x.Id)
            .ToPageListAsync(pageIndex, pageSize, totalCount);

        if (entities.Count == 0)
        {
            return (new List<MediaDownloadNotificationDto>(), totalCount.Value);
        }

        // 按配置名读取前缀（忽略 ModuleName，兼容历史遗留的模块名不一致）
        var returnPrefix = await GetConfigurationValueAsync("ReturnDownloadUrlPrefix");
        var replacePrefix = await GetConfigurationValueAsync("ReplaceUrlPrefix");

        var items = entities.Select(e => new MediaDownloadNotificationDto
        {
            FileName = MediaStorageHelper.GetFileName(e.SavePath),
            FileSize = e.Size,
            MimeType = e.MimeType,
            DownloadUrl = MediaStorageHelper.BuildDownloadUrl(
                e.SavePath, returnPrefix, replacePrefix, _mediaSpoolService.DownloadUrlPrefix),
            SourceType = "Telegram",
            SourceId = e.Id,
            ChatId = e.ChatId,
            ChatTitle = e.ChatTitle,
            Message = e.Message,
            CompletedAt = e.LastModificationTime ?? DateTime.UtcNow
        }).ToList();

        // 下发的媒体全部纳入取回保护，清理时跳过，避免下载过程中源文件被删除
        foreach (var entity in entities)
        {
            _retrievalTracker.MarkPending(entity.Id);
        }

        return (items, totalCount.Value);
    }

    /// <summary>
    /// 标记指定媒体的外链已生成（下载器取回本地后回写），把 IsExternalLinkGenerated 置 true
    /// </summary>
    /// <param name="id">MediaInfo 主键 Id</param>
    /// <returns>实体不存在返回 false</returns>
    public async Task<bool> MarkExternalLinkGeneratedAsync(long id)
    {
        var entity = await Repository.GetFirstOrDefaultAsync(x => x.Id == id);
        if (entity == null)
        {
            return false;
        }
        await EnsureOwnerAsync(entity);

        entity.IsExternalLinkGenerated = true;
        await Repository.UpdateAsync(entity);

        // 下载器已确认取回，解除取回保护
        _retrievalTracker.ClearPending(id);
        return true;
    }

    /// <summary>
    /// 仅删除指定媒体的物理文件（不删 DB 记录、不改任何字段）。
    /// 下载器取回本地后调用，以释放远程服务器存储空间。
    /// </summary>
    /// <param name="id">MediaInfo 主键 Id</param>
    /// <returns>实体不存在返回 false；存在返回 true（文件不存在视为已删除）</returns>
    public async Task<bool> DeletePhysicalFileAsync(long id)
    {
        var entity = await Repository.GetFirstOrDefaultAsync(x => x.Id == id);
        if (entity == null)
        {
            return false;
        }
        await EnsureOwnerAsync(entity);

        if (!string.IsNullOrWhiteSpace(entity.SavePath))
        {
            if (MediaStorageHelper.IsRemotePath(entity.SavePath))
            {
                await _mediaSpoolService.DeleteAsync(entity.SavePath);
            }
            else
            {
                // 经围栏解析后删除，防止被篡改的历史路径越出媒体根目录
                SpaceHelper.DeleteFile(await ResolveMediaFilePathAsync(entity.SavePath));
            }
        }

        return true;
    }

    /// <summary>
    /// 一键清理：删除已标记取回（IsExternalLinkGenerated=true）但服务器仍保留的媒体物理文件。
    /// 跳过仍被有效（未移除）外链引用的媒体，避免破坏外链内容。
    /// </summary>
    /// <returns>删除数、跳过数（被有效外链引用）、无需处理数（路径为空或文件不存在）</returns>
    public async Task<(int Deleted, int Skipped, int NoFile)> CleanupRetrievedFilesAsync()
    {
        var retrieved = await (await ApplyOwnerFilterAsync(Repository.GetQueryable()))
            .Where(x => x.IsExternalLinkGenerated)
            .ToListAsync();

        // 仍被有效（未移除）外链引用的媒体不删除
        var activeLinks = await _externalLinkRepository.GetListAsync(x => !x.IsRemove);
        var activeLinkIds = activeLinks.Select(x => x.Id).ToList();
        var referencedMediaIds = new HashSet<long>();
        if (activeLinkIds.Count > 0)
        {
            var linkMediaIds = await _externalLinkMediaIdRepository.GetListAsync(x => activeLinkIds.Contains(x.MediaExternalLinkId));
            referencedMediaIds = linkMediaIds.Select(x => x.MediaId).ToHashSet();
        }

        int deleted = 0, skipped = 0, noFile = 0;
        foreach (var media in retrieved)
        {
            if (referencedMediaIds.Contains(media.Id))
            {
                skipped++;
                continue;
            }

            if (string.IsNullOrWhiteSpace(media.SavePath))
            {
                noFile++;
                continue;
            }

            if (MediaStorageHelper.IsRemotePath(media.SavePath))
            {
                if (await _mediaSpoolService.DeleteAsync(media.SavePath))
                {
                    deleted++;
                }
                else
                {
                    noFile++;
                }
                continue;
            }

            // 经围栏解析后删除，路径越出媒体根目录的记录不处理
            string fullPath;
            try
            {
                fullPath = await ResolveMediaFilePathAsync(media.SavePath);
            }
            catch (BusinessException)
            {
                noFile++;
                continue;
            }

            if (!File.Exists(fullPath))
            {
                noFile++;
                continue;
            }

            SpaceHelper.DeleteFile(fullPath);
            deleted++;
        }

        return (deleted, skipped, noFile);
    }

    /// <summary>
    /// 解析远端媒体对应的外部下载地址（仅针对 ia:// 路径）
    /// </summary>
    public string ResolveRemoteDownloadUrl(string savePath)
    {
        return MediaStorageHelper.BuildDownloadUrl(
            savePath, null, null, _mediaSpoolService.DownloadUrlPrefix);
    }

    /// <summary>
    /// 按配置名读取值（忽略模块名，兼容历史遗留的 ModuleName 不一致；读不到返回 null）
    /// </summary>
    private async Task<string?> GetConfigurationValueAsync(string configurationName)
    {
        try
        {
            var info = await _configRepository.GetFirstOrDefaultAsync(x => x.ConfigurationName == configurationName);
            return info?.ConfigurationValue;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 将客户端提交的保存路径净化后落库：仅接受纯文件名（与 Telegram 采集管线一致，
    /// 完整路径由服务端按 SaveDrive 配置拼接），防止绝对路径/目录穿越借下载接口读取任意文件
    /// </summary>
    protected override async Task<MediaInfo> MapToEntityAsync(CreateUpdateMediaInfoDto input)
    {
        var entity = await base.MapToEntityAsync(input);
        entity.SavePath = await BuildSafeSavePathAsync(input.SavePath);
        return entity;
    }

    /// <summary>
    /// 更新路径同样走净化（幂等：已净化过的"根目录+文件名"再次落入得到相同结果）
    /// </summary>
    protected override async Task MapToEntityAsync(CreateUpdateMediaInfoDto input, MediaInfo entity)
    {
        await base.MapToEntityAsync(input, entity);
        entity.SavePath = await BuildSafeSavePathAsync(input.SavePath);
    }

    /// <summary>
    /// 客户端提交的 SavePath 扁平化为纯文件名，再与配置的媒体根目录拼接
    /// </summary>
    private async Task<string> BuildSafeSavePathAsync(string? savePath)
    {
        var fileName = Path.GetFileName((savePath ?? string.Empty).Replace('\\', '/'));
        if (string.IsNullOrWhiteSpace(fileName) || fileName == "." || fileName == "..")
        {
            throw new BusinessException("媒体保存路径非法");
        }

        var root = await GetMediaRootPathAsync();
        return Path.Combine(root, fileName);
    }

    /// <summary>
    /// 解析下载与删除用的绝对路径：经媒体目录白名单围栏校验，
    /// 防止被污染的记录越出允许目录读写任意文件
    /// </summary>
    public async Task<string> ResolveMediaFilePathAsync(string savePath)
    {
        return MediaPathGuard.ResolveContainedPath(await GetAllowedMediaRootsAsync(), savePath);
    }

    /// <summary>
    /// 获取允许访问的媒体根目录白名单（忽略模块名，兼容历史配置）
    /// </summary>
    private async Task<List<string>> GetAllowedMediaRootsAsync()
    {
        var photoPrefix = await GetConfigurationValueAsync("SavePhotoPathPrefix");
        var videoPrefix = await GetConfigurationValueAsync("SaveVideoPathPrefix");
        var replacePrefix = await GetConfigurationValueAsync("ReplaceUrlPrefix");
        var saveDrive = await GetConfigurationValueAsync("SaveDrive");

        return MediaPathGuard.BuildAllowedRoots(photoPrefix, videoPrefix, replacePrefix, saveDrive);
    }

    /// <summary>
    /// 读取媒体存储根目录（优先取已配置的媒体目录前缀，缺省回退 SaveDrive）
    /// </summary>
    private async Task<string> GetMediaRootPathAsync()
    {
        var roots = await GetAllowedMediaRootsAsync();
        if (roots.Count == 0)
        {
            throw new BusinessException("媒体存储根目录（SaveDrive）未配置");
        }

        return roots[0];
    }

    /// <summary>
    /// 获取图表数据（按聊天标题分组统计）
    /// </summary>
    /// <returns>图表数据 DTO</returns>
    public async Task<ChartDataDto> GetChartDataAsync()
    {
        var list = await FilterOwnedAsync(await Repository.GetListAsync());
        var temp = list.GroupBy(item => item.ChatTitle)
            .Select(item => new
            {
                Title = item.Key,
                Count = item.Count()
            });

        var dto = new ChartDataDto
        {
            Labels = new List<string>(temp.Count()),
            Datas = new List<int>(temp.Count())
        };

        foreach (var item in temp)
        {
            dto.Labels.Add(item.Title!);
            dto.Datas.Add(item.Count);
        }

        return dto;
    }

    /// <summary>
    /// 删除无效的媒体项（未下载完成且创建时间超过 1 分钟，仅当前用户可见的记录）
    /// </summary>
    public async Task DeleteInvalidItemsAsync()
    {
        var invalid = await (await ApplyOwnerFilterAsync(Repository.GetQueryable()))
            .Where(x =>
                !x.IsDownloadCompleted
                && x.CreationTime <= DateTime.Now.AddMinutes(-1))
            .ToListAsync();
        if (invalid.Count > 0)
        {
            await Repository.DeleteAsync(invalid);
        }
    }

    /// <summary>
    /// 将实体映射为输出 DTO
    /// </summary>
    /// <param name="entity">媒体信息实体</param>
    /// <returns>媒体信息 DTO</returns>
    protected override MediaInfoDto MapToGetOutputDto(MediaInfo entity)
    {
        return _mapper.MapToDto(entity);
    }

    /// <summary>
    /// 将创建输入 DTO 映射为实体
    /// </summary>
    /// <param name="input">创建/更新 DTO</param>
    /// <returns>媒体信息实体</returns>
    protected override MediaInfo MapToEntity(CreateUpdateMediaInfoDto input)
    {
        return new MediaInfo
        {
            MediaId = input.MediaId,
            ChatId = input.ChatId,
            ChatTitle = input.ChatTitle,
            Message = input.Message,
            Size = input.Size,
            SavePath = input.SavePath,
            MimeType = input.MimeType,
            IsExternalLinkGenerated = input.IsExternalLinkGenerated
        };
    }

    /// <summary>
    /// 将更新输入 DTO 映射到现有实体
    /// </summary>
    /// <param name="input">创建/更新 DTO</param>
    /// <param name="entity">媒体信息实体</param>
    protected override void MapToEntity(CreateUpdateMediaInfoDto input, MediaInfo entity)
    {
        entity.MediaId = input.MediaId;
        entity.ChatId = input.ChatId;
        entity.ChatTitle = input.ChatTitle;
        entity.Message = input.Message;
        entity.Size = input.Size;
        entity.SavePath = input.SavePath;
        entity.MimeType = input.MimeType;
        entity.IsExternalLinkGenerated = input.IsExternalLinkGenerated;
    }
}
