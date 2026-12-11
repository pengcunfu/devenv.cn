using DevEnv.Core.Components;

namespace DevEnv.Core.Updates;

/// <summary>
/// 更新载荷的本地暂存：把下载好的便携 zip 解压到 <c>Updates\{版本}\staging</c>。
/// 目录持久化在磁盘上，程序重启后仍可复用已下载的更新，不需要重新下载。
/// </summary>
public static class UpdateStaging
{
    public const string PayloadFileName = "payload.zip";
    private const string StagingDirectoryName = "staging";
    private const string PreparedMarkerFileName = ".prepared";

    public static string PayloadPath(string versionDirectory) =>
        Path.Combine(versionDirectory, PayloadFileName);

    /// <summary>
    /// 已解压完成且包含可执行文件的暂存目录根；没有则返回 null。
    /// 解压中途进程退出会留下半成品目录，所以必须见到完成标记才复用。
    /// 标记放在版本目录而不是 staging 里：staging 会被整体复制进安装目录。
    /// </summary>
    public static string? FindPrepared(string versionDirectory)
    {
        if (!File.Exists(Path.Combine(versionDirectory, PreparedMarkerFileName)))
            return null;

        string staging = Path.Combine(versionDirectory, StagingDirectoryName);
        return Directory.Exists(staging) ? LocatePayloadRoot(staging) : null;
    }

    /// <summary>解压 zip 到版本目录下的 staging，返回可直接作为更新载荷根目录的路径。</summary>
    public static string Prepare(string zipPath, string versionDirectory)
    {
        string? prepared = FindPrepared(versionDirectory);
        if (prepared is not null)
            return prepared;

        string staging = Path.Combine(versionDirectory, StagingDirectoryName);
        try
        {
            TryDeleteDirectory(staging);
            ComponentInstaller.ExtractZipSafe(zipPath, staging);

            string root = LocatePayloadRoot(staging)
                ?? throw new InvalidDataException($"更新包中缺少 {HostIdentity.ExecutableFileName}");
            File.WriteAllText(
                Path.Combine(versionDirectory, PreparedMarkerFileName),
                DateTime.UtcNow.ToString("O"));
            return root;
        }
        catch
        {
            // 半成品不能留给下一次复用。
            TryDeleteDirectory(staging);
            throw;
        }
    }

    /// <summary>删除版本目录下的暂存内容（保留已下载的 payload.zip 仍可重新解压）。</summary>
    public static void DeletePrepared(string versionDirectory)
    {
        TryDeleteDirectory(Path.Combine(versionDirectory, StagingDirectoryName));
        TryDeleteFile(Path.Combine(versionDirectory, PreparedMarkerFileName));
    }

    /// <summary>便携包允许 exe 在 zip 根目录或某个子目录里，两者都接受。</summary>
    private static string? LocatePayloadRoot(string staging)
    {
        if (File.Exists(Path.Combine(staging, HostIdentity.ExecutableFileName)))
            return staging;

        string? nested = Directory
            .EnumerateFiles(staging, HostIdentity.ExecutableFileName, SearchOption.AllDirectories)
            .FirstOrDefault();
        return nested is null ? null : Path.GetDirectoryName(nested);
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

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch
        {
            // 暂存目录删除失败不影响更新流程，下一次解压会重建。
        }
    }
}
