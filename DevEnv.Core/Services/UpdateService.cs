using System.Diagnostics;
using System.Net.Http;
using System.Text;
using DevEnv.Core.Components;
using DevEnv.Core.Models;
using DevEnv.Core.Updates;

namespace DevEnv.Core.Services;

/// <summary>
/// 自研自更新状态机（检查 → 下载 zip → SHA256 校验 → 解压暂存 → 第二进程替换重启）。
/// 更新源是 GitHub Releases 的 <c>latest.json</c> 静态地址，不调用 api.github.com，避免限流。
/// 可用环境变量 <c>DEVENV_UPDATE_MANIFEST</c> 覆盖清单地址（本地联调）。
/// </summary>
public sealed class UpdateService
{
    public const string DefaultManifestUrl =
        "https://github.com/pengcunfu/devenv.cn/releases/latest/download/latest.json";
    public const string ManifestEnvVar = "DEVENV_UPDATE_MANIFEST";

    private static readonly HttpClient Http = CreateHttpClient();

    private UpdateManifest? _pending;
    private volatile string? _stagedDirectory;
    private volatile int _downloadProgress;
    private volatile bool _downloading;
    private string? _lastError;

    // 检查更新后的"后台恢复暂存"与用户点击下载可能同时解压同一目录，必须串行化。
    private readonly object _stagingGate = new();

    // 下载任务先等恢复任务结束，避免一边校验 / 解压、一边覆盖 payload.zip。
    private volatile Task? _restoreTask;

    public bool CanUpdate => CanSelfUpdate();

    public bool HasBackup
    {
        get
        {
            string? exe = Environment.ProcessPath;
            return exe is not null && File.Exists(exe + UpdatePaths.BackupSuffix);
        }
    }

    public UpdateStatusView GetStatus() => new()
    {
        IsInstalled = CanUpdate,
        CanUpdate = CanUpdate,
        HasBackup = HasBackup,
        CurrentVersion = AppVersionInfo.Display,
        PendingVersion = _pending?.Version,
        Downloading = _downloading,
        ReadyToApply = _pending is not null
                       && !string.IsNullOrWhiteSpace(_stagedDirectory)
                       && Directory.Exists(_stagedDirectory),
        DownloadProgress = _downloadProgress,
        Error = _lastError,
    };

    public async Task<OperationResult> CheckAsync()
    {
        try
        {
            _lastError = null;
            UpdateManifest manifest = await FetchManifestAsync().ConfigureAwait(false);

            if (!manifest.IsNewerThan(AppVersionInfo.Current))
            {
                _pending = null;
                return OperationResult.Success("已是最新版本");
            }

            _pending = manifest;
            RestoreStagedUpdate(manifest);
            return OperationResult.Success($"发现新版本 {manifest.Version}");
        }
        catch (Exception ex)
        {
            _lastError = ex.Message;
            _pending = null;
            return OperationResult.Fail(ex.Message);
        }
    }

    public OperationResult StartDownload()
    {
        if (_pending is null)
            return OperationResult.Fail("请先检查更新");
        if (_downloading)
            return OperationResult.Fail("正在下载");
        if (!CanUpdate)
            return OperationResult.Fail("当前安装不支持自动更新，请手动下载新版");

        UpdateManifest manifest = _pending;
        string directory = Path.Combine(UpdatePaths.UpdatesRoot, manifest.Version);

        // 上次已经解压完成（例如重启过程序）：直接交给用户应用，不重新下载。
        string? prepared = UpdateStaging.FindPrepared(directory);
        if (prepared is not null)
        {
            _stagedDirectory = prepared;
            _downloadProgress = 100;
            Log($"复用已就绪的更新暂存：{prepared}");
            return OperationResult.Success("更新已下载完成");
        }

        _downloading = true;
        _downloadProgress = 0;
        _lastError = null;

        _ = Task.Run(async () =>
        {
            try
            {
                // 恢复任务可能正在校验 / 解压同一个 payload.zip，先等它结束再下载。
                Task? restore = _restoreTask;
                if (restore is not null)
                    await restore.ConfigureAwait(false);

                Directory.CreateDirectory(directory);
                string zipPath = UpdateStaging.PayloadPath(directory);

                // 已下载好的包校验通过就跳过下载（网络中断 / 程序重启后仍可继续）。
                bool cached = File.Exists(zipPath)
                    && await ComponentInstaller
                        .MatchesSha256Async(zipPath, manifest.Sha256)
                        .ConfigureAwait(false);
                if (cached)
                {
                    Log($"复用已下载的更新包：{zipPath}");
                }
                else
                {
                    await DownloadAsync(manifest, zipPath).ConfigureAwait(false);
                }

                string staged;
                lock (_stagingGate)
                {
                    staged = UpdateStaging.Prepare(zipPath, directory);
                }

                _stagedDirectory = staged;
                _downloadProgress = 100;
                Log($"更新包已就绪：{staged}");
            }
            catch (Exception ex)
            {
                _lastError = ex.Message;
                _stagedDirectory = null;
                Log("下载 / 解压更新失败：" + ex);
            }
            finally
            {
                _downloading = false;
            }
        });

        return OperationResult.Success();
    }

    public OperationResult ApplyAndRestart()
    {
        if (_pending is null)
            return OperationResult.Fail("没有待应用的更新");
        if (Environment.ProcessPath is null)
            return OperationResult.Fail("无法定位当前程序路径");

        string? staged = _stagedDirectory;
        if (string.IsNullOrWhiteSpace(staged) || !Directory.Exists(staged))
        {
            // 程序可能在下载完成后重启过，暂存只存在磁盘上；最后一刻再尝试恢复一次。
            string directory = Path.Combine(UpdatePaths.UpdatesRoot, _pending.Version);
            staged = UpdateStaging.FindPrepared(directory);
            if (staged is null)
            {
                string zipPath = UpdateStaging.PayloadPath(directory);
                if (File.Exists(zipPath))
                {
                    try
                    {
                        lock (_stagingGate)
                        {
                            staged = UpdateStaging.Prepare(zipPath, directory);
                        }
                        Log($"应用更新前解压已下载的更新包：{staged}");
                    }
                    catch (Exception ex)
                    {
                        Log("应用更新前解压失败：" + ex);
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(staged) || !Directory.Exists(staged))
                return OperationResult.Fail("更新尚未下载完成，请重新检查并下载");
            _stagedDirectory = staged;
        }

        try
        {
            string arguments =
                $"--updater apply --payload \"{staged}\" --pid {Environment.ProcessId} " +
                $"--to {_pending.Version} --from {AppVersionInfo.Display}";

            Log($"启动更新器：{Environment.ProcessPath} {arguments}");
            Process.Start(new ProcessStartInfo(Environment.ProcessPath, arguments)
            {
                UseShellExecute = false,
            });

            HostCallbacks.OnBeforeExitForUpdate?.Invoke();
            return OperationResult.Success("正在应用更新并重启");
        }
        catch (Exception ex)
        {
            Log("启动更新器失败：" + ex);
            return OperationResult.Fail(ex.Message);
        }
    }

    /// <summary>手动回滚到上一版本；没有备份时返回 false。</summary>
    public bool RollbackAndRestart()
    {
        if (!HasBackup || Environment.ProcessPath is null)
            return false;

        string arguments = $"--updater rollback --pid {Environment.ProcessId}";
        Process.Start(new ProcessStartInfo(Environment.ProcessPath, arguments)
        {
            UseShellExecute = false,
        });
        HostCallbacks.OnBeforeExitForUpdate?.Invoke();
        return true;
    }

    private static async Task<UpdateManifest> FetchManifestAsync()
    {
        string url = Environment.GetEnvironmentVariable(ManifestEnvVar) ?? string.Empty;
        if (string.IsNullOrWhiteSpace(url))
            url = DefaultManifestUrl;

        try
        {
            string json = await Http.GetStringAsync(url).ConfigureAwait(false);
            return UpdateManifestParser.Parse(json);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new InvalidOperationException($"无法解析更新清单：{url}", ex);
        }
    }

    private async Task DownloadAsync(UpdateManifest manifest, string destination)
    {
        using HttpResponseMessage response = await Http
            .GetAsync(manifest.Url, HttpCompletionOption.ResponseHeadersRead)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        long total = response.Content.Headers.ContentLength ?? manifest.Size;
        await using Stream input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);

        // File.Create 独占打开目标文件；必须在 SHA256 校验前关掉写句柄，
        // 否则校验会报「文件正被另一个进程使用」，整次更新失败。
        await using (FileStream output = File.Create(destination))
        {
            byte[] buffer = new byte[81920];
            long read = 0;
            int count;
            while ((count = await input.ReadAsync(buffer).ConfigureAwait(false)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, count)).ConfigureAwait(false);
                read += count;
                if (total > 0)
                    _downloadProgress = (int)Math.Min(99, read * 99 / total);
            }
        }

        _downloadProgress = 99;
        if (!await ComponentInstaller.MatchesSha256Async(destination, manifest.Sha256).ConfigureAwait(false))
        {
            TryDeleteFile(destination);
            throw new InvalidOperationException("更新包 SHA256 校验失败");
        }
    }

    /// <summary>
    /// 发现新版本后恢复磁盘上的暂存状态：上次已经解压好的直接可用；
    /// 只有 payload.zip 时在后台校验并解压（不阻塞 UI，也不重复下载）。
    /// </summary>
    private void RestoreStagedUpdate(UpdateManifest manifest)
    {
        string directory = Path.Combine(UpdatePaths.UpdatesRoot, manifest.Version);

        string? prepared = UpdateStaging.FindPrepared(directory);
        if (prepared is not null)
        {
            _stagedDirectory = prepared;
            _downloadProgress = 100;
            return;
        }

        string zipPath = UpdateStaging.PayloadPath(directory);
        if (!File.Exists(zipPath))
            return;

        Log($"发现已下载的更新包，尝试复用：{zipPath}");
        _restoreTask = Task.Run(async () =>
        {
            try
            {
                // 用户已经开始下载（可能正在覆盖 zip）时让下载任务负责解压。
                if (_downloading)
                    return;

                if (!await ComponentInstaller
                        .MatchesSha256Async(zipPath, manifest.Sha256)
                        .ConfigureAwait(false))
                {
                    // 校验失败时若用户刚好点了下载，别把正在下载的包删掉。
                    if (_downloading)
                        return;
                    Log("已下载的更新包校验失败，等待重新下载");
                    TryDeleteFile(zipPath);
                    return;
                }

                if (_downloading || !ReferenceEquals(_pending, manifest))
                    return;

                string staged;
                lock (_stagingGate)
                {
                    if (_downloading)
                        return;
                    staged = UpdateStaging.Prepare(zipPath, directory);
                }

                if (ReferenceEquals(_pending, manifest))
                {
                    _stagedDirectory = staged;
                    _downloadProgress = 100;
                    Log($"已恢复更新暂存：{staged}");
                }
            }
            catch (Exception ex)
            {
                Log("恢复更新暂存失败：" + ex.Message);
            }
        });
    }

    private static void Log(string message)
    {
        try
        {
            Directory.CreateDirectory(UpdatePaths.LocalRoot);
            File.AppendAllText(
                UpdatePaths.ClientLogPath,
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}",
                Encoding.UTF8);
        }
        catch
        {
            // 日志失败不影响更新流程。
        }
    }

    private static bool CanSelfUpdate()
    {
        string? processPath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(processPath))
            return false;

        string installDirectory = Path.GetDirectoryName(processPath) ?? string.Empty;
        if (string.IsNullOrWhiteSpace(installDirectory) || !Directory.Exists(installDirectory))
            return false;

        // 开发构建 / 非单文件发布：目录里有宿主 dll，不能原地替换。
        if (File.Exists(Path.Combine(installDirectory, HostIdentity.AssemblyFileName)))
            return false;

        // 旧 Velopack 安装：current 目录由 Update.exe 管理，不能按便携版替换。
        string directoryName = new DirectoryInfo(installDirectory).Name;
        if (string.Equals(directoryName, "current", StringComparison.OrdinalIgnoreCase))
            return false;
        string? parent = Directory.GetParent(installDirectory)?.FullName;
        if (parent is not null && File.Exists(Path.Combine(parent, "Update.exe")))
            return false;

        try
        {
            string probe = Path.Combine(installDirectory, $".write-test-{Guid.NewGuid():N}");
            File.WriteAllText(probe, string.Empty);
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"DevEnv/{AppVersionInfo.Display}");
        return client;
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
        }
    }
}
