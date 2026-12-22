using System;
using System.IO;
using System.Linq;
using DFApp.Web.Infrastructure;

namespace DFApp.Web.Services.Media;

/// <summary>
/// 媒体存储路径与下载 URL 助手，兼容本地路径与 ia:// 远端溢出中转路径
/// </summary>
public static class MediaStorageHelper
{
    public const string RemotePrefix = "ia://";

    /// <summary>
    /// 判断是否为存储在 ia 溢出中转节点的媒体路径
    /// </summary>
    public static bool IsRemotePath(string? savePath)
    {
        return !string.IsNullOrWhiteSpace(savePath)
            && savePath.StartsWith(RemotePrefix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 从 ia:// 路径中提取并校验安全的相对路径
    /// </summary>
    public static string GetRemoteRelativePath(string savePath)
    {
        if (!IsRemotePath(savePath))
        {
            throw new BusinessException("不是有效的远端媒体路径");
        }

        var relative = savePath[RemotePrefix.Length..].Replace('\\', '/').TrimStart('/');
        return ValidateRelativePath(relative);
    }

    /// <summary>
    /// 拼接远端媒体路径
    /// </summary>
    public static string ToRemotePath(string relativePath)
    {
        return $"{RemotePrefix}{ValidateRelativePath(relativePath)}";
    }

    /// <summary>
    /// 根据本地 SavePath 与 ReplaceUrlPrefix 计算相对路径（如 Video/123/abc.mp4）
    /// </summary>
    public static string ToRelativePath(string savePath, string? replacePrefix)
    {
        if (IsRemotePath(savePath))
        {
            return GetRemoteRelativePath(savePath);
        }

        if (string.IsNullOrWhiteSpace(savePath))
        {
            throw new BusinessException("媒体路径为空");
        }

        var normalizedSave = savePath.Replace('\\', '/');
        var relative = normalizedSave;
        if (!string.IsNullOrWhiteSpace(replacePrefix))
        {
            var normalizedReplace = replacePrefix.Replace('\\', '/');
            if (normalizedSave.StartsWith(normalizedReplace, StringComparison.OrdinalIgnoreCase))
            {
                relative = normalizedSave[normalizedReplace.Length..];
            }
            else
            {
                relative = normalizedSave.Replace(normalizedReplace, string.Empty, StringComparison.OrdinalIgnoreCase);
            }
        }

        return ValidateRelativePath(relative.TrimStart('/'));
    }

    /// <summary>
    /// 校验相对路径，禁止绝对路径、空段、隐藏段和目录穿越
    /// </summary>
    public static string ValidateRelativePath(string relativePath)
    {
        var normalized = (relativePath ?? string.Empty).Replace('\\', '/').Trim('/');
        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw new BusinessException("媒体相对路径非法");
        }

        var segments = normalized.Split('/');
        if (segments.Any(s => string.IsNullOrWhiteSpace(s) || s == "." || s == ".." || s.StartsWith('.')))
        {
            throw new BusinessException("媒体相对路径包含非法路径段");
        }

        foreach (var ch in normalized)
        {
            var ok = (ch >= 'a' && ch <= 'z')
                || (ch >= 'A' && ch <= 'Z')
                || (ch >= '0' && ch <= '9')
                || ch == '.' || ch == '_' || ch == '-' || ch == '/';
            if (!ok)
            {
                throw new BusinessException($"媒体相对路径包含不支持的字符: {ch}");
            }
        }

        return normalized;
    }

    /// <summary>
    /// 按存储位置构造下载地址：ia:// 使用远端前缀，其余使用本地前缀
    /// </summary>
    public static string BuildDownloadUrl(
        string? savePath,
        string? localReturnPrefix,
        string? replacePrefix,
        string? remoteReturnPrefix)
    {
        if (string.IsNullOrWhiteSpace(savePath))
        {
            return string.Empty;
        }

        if (IsRemotePath(savePath))
        {
            if (string.IsNullOrWhiteSpace(remoteReturnPrefix))
            {
                return string.Empty;
            }

            var rel = GetRemoteRelativePath(savePath);
            return $"{remoteReturnPrefix.TrimEnd('/')}/{rel}";
        }

        if (string.IsNullOrWhiteSpace(localReturnPrefix) || string.IsNullOrWhiteSpace(replacePrefix))
        {
            return string.Empty;
        }

        var relative = savePath.Replace(replacePrefix, string.Empty).Replace("\\", "/").TrimStart('/');
        return $"{localReturnPrefix.TrimEnd('/')}/{relative}";
    }

    /// <summary>
    /// 获取文件名（兼容 ia:// 与本地路径）
    /// </summary>
    public static string GetFileName(string? savePath)
    {
        if (string.IsNullOrWhiteSpace(savePath))
        {
            return string.Empty;
        }

        var normalized = IsRemotePath(savePath)
            ? savePath[RemotePrefix.Length..]
            : savePath;
        return Path.GetFileName(normalized.Replace('\\', '/'));
    }
}
