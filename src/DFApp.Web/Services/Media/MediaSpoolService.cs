using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DFApp.Web.Services.Media;

/// <summary>
/// 基于受限 SSH 强制命令的 ia 媒体溢出中转实现
/// </summary>
public class MediaSpoolService : IMediaSpoolService
{
    private readonly MediaSpoolOptions _options;
    private readonly ILogger<MediaSpoolService> _logger;

    public MediaSpoolService(IOptions<MediaSpoolOptions> options, ILogger<MediaSpoolService> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public bool IsEnabled => _options.Enabled
        && !string.IsNullOrWhiteSpace(_options.Host)
        && !string.IsNullOrWhiteSpace(_options.SshKeyPath)
        && !string.IsNullOrWhiteSpace(_options.KnownHostsPath);

    public double TriggerFreeSpaceMB => _options.TriggerFreeSpaceMB;

    public string DownloadUrlPrefix => _options.DownloadUrlPrefix;

    public async Task<string?> TryOffloadAsync(
        string localFilePath,
        string relativePath,
        CancellationToken cancellationToken = default)
    {
        if (!IsEnabled)
        {
            return null;
        }

        if (!File.Exists(localFilePath))
        {
            _logger.LogWarning("媒体溢出跳过：本地文件不存在 {Path}", localFilePath);
            return null;
        }

        string safeRelative;
        try
        {
            safeRelative = MediaStorageHelper.ValidateRelativePath(relativePath);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "媒体溢出跳过：相对路径非法 {RelativePath}", relativePath);
            return null;
        }

        var fileInfo = new FileInfo(localFilePath);
        if (fileInfo.Length <= 0)
        {
            return null;
        }

        var remoteCmd = $"put {safeRelative} {fileInfo.Length}";
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Max(10, _options.TimeoutSeconds)));

        using var process = StartSshProcess(remoteCmd, redirectStdin: true);
        if (process == null)
        {
            return null;
        }

        try
        {
            var stdoutTask = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
            var stderrTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);

            await using (var fs = new FileStream(localFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true))
            {
                await fs.CopyToAsync(process.StandardInput.BaseStream, 65536, timeoutCts.Token);
            }
            process.StandardInput.Close();

            await process.WaitForExitAsync(timeoutCts.Token);
            var stdout = (await stdoutTask).Trim();
            var stderr = (await stderrTask).Trim();

            if (process.ExitCode == 28)
            {
                _logger.LogWarning("ia 媒体中转空间已满，放弃溢出转存: {RelativePath} ({Detail})", safeRelative, stderr);
                return null;
            }

            if (process.ExitCode != 0 || !stdout.StartsWith("ok ", StringComparison.Ordinal))
            {
                _logger.LogWarning("ia 媒体溢出转存失败: exit={ExitCode}, stdout={Stdout}, stderr={Stderr}",
                    process.ExitCode, stdout, stderr);
                return null;
            }

            var remotePath = MediaStorageHelper.ToRemotePath(safeRelative);
            _logger.LogInformation("媒体已溢出转存至 ia: {RemotePath} ({Bytes} bytes)", remotePath, fileInfo.Length);
            return remotePath;
        }
        catch (Exception ex)
        {
            TryKill(process);
            _logger.LogWarning(ex, "ia 媒体溢出转存异常: {RelativePath}", safeRelative);
            return null;
        }
    }

    public async Task<bool> DeleteAsync(string remoteOrRelativePath, CancellationToken cancellationToken = default)
    {
        if (!IsEnabled)
        {
            return false;
        }

        string safeRelative;
        try
        {
            safeRelative = MediaStorageHelper.IsRemotePath(remoteOrRelativePath)
                ? MediaStorageHelper.GetRemoteRelativePath(remoteOrRelativePath)
                : MediaStorageHelper.ValidateRelativePath(remoteOrRelativePath);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "远端媒体删除跳过：路径非法 {Path}", remoteOrRelativePath);
            return false;
        }

        var remoteCmd = $"delete {safeRelative}";
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Min(60, Math.Max(10, _options.TimeoutSeconds))));

        using var process = StartSshProcess(remoteCmd, redirectStdin: false);
        if (process == null)
        {
            return false;
        }

        try
        {
            var stdoutTask = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
            var stderrTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);
            await process.WaitForExitAsync(timeoutCts.Token);

            var stdout = (await stdoutTask).Trim();
            var stderr = (await stderrTask).Trim();
            if (process.ExitCode != 0)
            {
                _logger.LogWarning("删除 ia 媒体文件失败: path={Path}, exit={ExitCode}, stderr={Stderr}",
                    safeRelative, process.ExitCode, stderr);
                return false;
            }

            _logger.LogInformation("已删除 ia 媒体文件: {Path} ({Result})", safeRelative, stdout);
            return true;
        }
        catch (Exception ex)
        {
            TryKill(process);
            _logger.LogWarning(ex, "删除 ia 媒体文件异常: {Path}", safeRelative);
            return false;
        }
    }

    private Process? StartSshProcess(string remoteCommand, bool redirectStdin)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "ssh",
            RedirectStandardInput = redirectStdin,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        // 使用 -F /dev/null 规避宿主机 /etc/ssh/ssh_config 潜在误配指令
        psi.ArgumentList.Add("-F");
        psi.ArgumentList.Add("/dev/null");
        psi.ArgumentList.Add("-i");
        psi.ArgumentList.Add(_options.SshKeyPath);
        psi.ArgumentList.Add("-o");
        psi.ArgumentList.Add("BatchMode=yes");
        psi.ArgumentList.Add("-o");
        psi.ArgumentList.Add("StrictHostKeyChecking=yes");
        psi.ArgumentList.Add("-o");
        psi.ArgumentList.Add($"UserKnownHostsFile={_options.KnownHostsPath}");
        psi.ArgumentList.Add("-o");
        psi.ArgumentList.Add("ConnectTimeout=15");
        psi.ArgumentList.Add("-p");
        psi.ArgumentList.Add(_options.Port.ToString());
        psi.ArgumentList.Add($"{_options.User}@{_options.Host}");
        psi.ArgumentList.Add(remoteCommand);

        try
        {
            return Process.Start(psi);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "启动 ssh 进程失败");
            return null;
        }
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // 进程可能已退出，忽略回收异常
        }
    }
}
