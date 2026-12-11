using System.Diagnostics;

namespace DevEnv.Core;

/// <summary>
/// 随主程序嵌入的独立小工具（WxMedia 四件套与 WiFi 密码查看器）。
/// exe 以 embedded resource 的形式编译进程序（bundled/apps/...），
/// 首次使用时由 <see cref="BundledResources"/> 解压到本地缓存，再从缓存目录启动，
/// 发布目录仍然只需要一个燧岚开发盒子.exe。
/// </summary>
public static class BundledTools
{
    /// <summary>工具键与嵌入的 exe 文件名；显示名与菜单分类在宿主视图模型里维护。</summary>
    public static readonly (string Key, string FileName)[] Catalog =
    [
        ("wx-image", "WxImage.exe"),
        ("wx-music", "WxMusic.exe"),
        ("wx-video", "WxVideo.exe"),
        ("wx-note", "WxNote.exe"),
        ("wifi-password", "WiFiPasswordViewer.exe"),
    ];

    public static bool Contains(string key) =>
        Catalog.Any(item => string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase));

    /// <summary>启动指定的内嵌工具；未知键或文件缺失时返回 false 并给出原因。</summary>
    public static bool TryRun(string key, out string? error)
    {
        error = null;
        string? fileName = Catalog
            .Where(item => string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase))
            .Select(item => item.FileName)
            .FirstOrDefault();
        if (fileName is null)
        {
            error = "未知的内置工具";
            return false;
        }

        try
        {
            string path = BundledResources.GetPath($"apps/{fileName}");
            if (!File.Exists(path))
            {
                error = $"内置工具缺失：{fileName}";
                return false;
            }

            Process.Start(new ProcessStartInfo(path)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(path)!,
            });
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }
}
