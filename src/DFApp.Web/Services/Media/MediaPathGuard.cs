using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DFApp.Web.Infrastructure;

namespace DFApp.Web.Services.Media;

/// <summary>
/// 媒体路径围栏：将保存路径解析到允许的媒体根目录白名单内，越界即拒绝。
/// 所有媒体物理文件的读取与删除都必须经过此围栏，防止配置被篡改或历史脏数据导致任意文件读写
/// </summary>
public static class MediaPathGuard
{
    /// <summary>
    /// 基于媒体目录配置构建允许的绝对根目录白名单。
    /// 优先使用具体媒体目录前缀；仅在前缀全部为空时才回退到 SaveDrive（防止 SaveDrive="/" 放宽围栏）
    /// </summary>
    public static List<string> BuildAllowedRoots(
        string? savePhotoPathPrefix,
        string? saveVideoPathPrefix,
        string? replaceUrlPrefix,
        string? saveDrive)
    {
        var roots = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddRoot(string? rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
            {
                return;
            }

            var normalized = Path.GetFullPath(rawPath.Trim());
            if (seen.Add(normalized))
            {
                roots.Add(normalized);
            }
        }

        string? normalizedPhotoRoot = null;
        if (!string.IsNullOrWhiteSpace(savePhotoPathPrefix))
        {
            normalizedPhotoRoot = Path.GetFullPath(savePhotoPathPrefix.Trim());
            AddRoot(normalizedPhotoRoot);
        }

        AddRoot(saveVideoPathPrefix);
        AddRoot(replaceUrlPrefix);

        // 兼容 ExternalLinkService 在照片目录父级生成的 zip 包，但禁止把文件系统根目录加入白名单
        if (!string.IsNullOrWhiteSpace(normalizedPhotoRoot))
        {
            var trimmedPhotoRoot = normalizedPhotoRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var parent = string.IsNullOrEmpty(trimmedPhotoRoot) ? null : Path.GetDirectoryName(trimmedPhotoRoot);
            if (!string.IsNullOrWhiteSpace(parent) &&
                !string.Equals(parent, Path.GetPathRoot(parent), StringComparison.OrdinalIgnoreCase))
            {
                AddRoot(parent);
            }
        }

        if (roots.Count == 0)
        {
            AddRoot(saveDrive);
        }

        return roots;
    }

    /// <summary>
    /// 单根目录重载：解析路径并校验包含关系
    /// </summary>
    public static string ResolveContainedPath(string root, string savePath)
    {
        if (string.IsNullOrWhiteSpace(root))
        {
            throw new BusinessException("媒体存储根目录（SaveDrive）未配置");
        }

        return ResolveContainedPath(new[] { root }, savePath);
    }

    /// <summary>
    /// 解析路径并校验是否落在允许的媒体根目录白名单内。
    /// 优先按直接路径（绝对路径或相对当前工作目录）解析，再尝试相对各允许根目录补全
    /// </summary>
    public static string ResolveContainedPath(IReadOnlyCollection<string> allowedRoots, string savePath)
    {
        if (allowedRoots == null)
        {
            throw new BusinessException("媒体存储根目录未配置");
        }

        var normalizedRoots = allowedRoots
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(r => Path.GetFullPath(r.Trim()))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (normalizedRoots.Count == 0)
        {
            throw new BusinessException("媒体存储根目录未配置");
        }

        if (string.IsNullOrWhiteSpace(savePath))
        {
            throw new BusinessException("媒体文件路径为空");
        }

        var directFullPath = Path.GetFullPath(savePath);
        if (normalizedRoots.Any(root => IsContainedIn(directFullPath, root)))
        {
            return directFullPath;
        }

        if (!Path.IsPathRooted(savePath))
        {
            foreach (var root in normalizedRoots)
            {
                var combinedFullPath = Path.GetFullPath(Path.Combine(root, savePath));
                if (IsContainedIn(combinedFullPath, root))
                {
                    return combinedFullPath;
                }
            }
        }

        throw new BusinessException("媒体文件路径越出存储根目录");
    }

    /// <summary>
    /// 判断绝对路径是否位于指定根目录内（兼容以分隔符结尾的根，如 "/" 或 "D:\"）
    /// </summary>
    private static bool IsContainedIn(string fullPath, string normalizedRoot)
    {
        var rootPrefix = normalizedRoot.EndsWith(Path.DirectorySeparatorChar) ||
                         normalizedRoot.EndsWith(Path.AltDirectorySeparatorChar)
            ? normalizedRoot
            : normalizedRoot + Path.DirectorySeparatorChar;

        return fullPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(fullPath, normalizedRoot, StringComparison.OrdinalIgnoreCase);
    }
}
