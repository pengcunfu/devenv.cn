using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace DevEnv.Core;

/// <summary>
/// 随 exe 嵌入的内置资源（图标、熔岩配置模板、7zr.exe）。
/// 首次使用时解压到 %LOCALAPPDATA%\DevEnv\BundledResources\{内容指纹}，
/// 发布目录因此只需一个 exe（外加 NOTICE），不再带 Resources/。
/// </summary>
public static class BundledResources
{
    private const string ResourcePrefix = "bundled/";
    private const string ReadyMarker = ".ready";

    private static readonly Lazy<string> RootLazy =
        new(ResolveRoot, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>已解压的内置资源根目录（首次访问时解压）。</summary>
    public static string Root => RootLazy.Value;

    /// <summary>资源内某个文件的完整路径；相对路径用 / 或 \ 均可。</summary>
    public static string GetPath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
            throw new ArgumentException("资源路径不能为空", nameof(relativePath));

        string normalized = relativePath.Replace('\\', '/').TrimStart('/');
        if (normalized.Split('/').Any(segment => segment is "" or "." or ".."))
            throw new ArgumentException($"非法内置资源路径: {relativePath}", nameof(relativePath));

        return Path.Combine(Root, normalized.Replace('/', Path.DirectorySeparatorChar));
    }

    private static string ResolveRoot()
    {
        // 熔岩配置与 7zr 嵌在 DevEnv.Core，图标和 LICENSE 嵌在宿主程序集。
        // 单文件发布后二者都能通过 Assembly.GetManifestResourceStream 读取。
        List<EmbeddedItem> items = new[] { typeof(BundledResources).Assembly, Assembly.GetEntryAssembly() }
            .Where(assembly => assembly is not null)
            .Distinct()
            .SelectMany(assembly => assembly!.GetManifestResourceNames()
                .Where(name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal))
                .Select(name => new EmbeddedItem(assembly, name)))
            .OrderBy(item => item.Name, StringComparer.Ordinal)
            .ToList();
        if (items.Count == 0)
            throw new InvalidOperationException("程序未包含 bundled 嵌入资源");

        string cacheParent = Path.Combine(GetCacheRoot(), "DevEnv", "BundledResources");
        string root = Path.Combine(cacheParent, ContentKey(items));
        if (File.Exists(Path.Combine(root, ReadyMarker)))
            return root;

        Directory.CreateDirectory(cacheParent);
        string staging = root + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            ExtractTo(items, staging);
            File.WriteAllText(Path.Combine(staging, ReadyMarker), "");
            if (Directory.Exists(root))
                TryDeleteDirectory(root);
            try
            {
                Directory.Move(staging, root);
            }
            catch (IOException) when (File.Exists(Path.Combine(root, ReadyMarker)))
            {
                TryDeleteDirectory(staging);
            }
        }
        catch
        {
            TryDeleteDirectory(staging);
            throw;
        }

        PruneOldVersions(cacheParent, Path.GetFileName(root));
        return root;
    }

    private static string GetCacheRoot()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return string.IsNullOrEmpty(local) ? Path.GetTempPath() : local;
    }

    private sealed record EmbeddedItem(Assembly Assembly, string Name);

    private static string ContentKey(IReadOnlyList<EmbeddedItem> items)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[81920];
        foreach (EmbeddedItem item in items)
        {
            hash.AppendData(Encoding.UTF8.GetBytes(item.Name));
            using Stream stream = item.Assembly.GetManifestResourceStream(item.Name)!;
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                hash.AppendData(buffer, 0, read);
        }
        return Convert.ToHexString(hash.GetHashAndReset())[..16].ToLowerInvariant();
    }

    private static void ExtractTo(IReadOnlyList<EmbeddedItem> items, string destination)
    {
        foreach (EmbeddedItem item in items)
        {
            string relative = item.Name[ResourcePrefix.Length..].Replace('\\', '/');
            if (relative.Split('/').Any(segment => segment is "" or "." or ".."))
                throw new InvalidOperationException($"非法 bundled 资源名: {item.Name}");

            string path = Path.Combine(
                destination, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using Stream source = item.Assembly.GetManifestResourceStream(item.Name)!;
            using FileStream target = File.Create(path);
            source.CopyTo(target);
        }
    }

    private static void PruneOldVersions(string cacheParent, string keep)
    {
        try
        {
            DateTime threshold = DateTime.UtcNow.AddHours(-1);
            foreach (string dir in Directory.EnumerateDirectories(cacheParent))
            {
                if (string.Equals(Path.GetFileName(dir), keep, StringComparison.OrdinalIgnoreCase))
                    continue;
                try
                {
                    if (Directory.GetLastWriteTimeUtc(dir) < threshold)
                        TryDeleteDirectory(dir);
                }
                catch
                {
                }
            }
        }
        catch
        {
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }
        catch
        {
        }
    }
}
