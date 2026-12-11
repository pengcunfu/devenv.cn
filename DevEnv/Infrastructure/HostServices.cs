using System.IO;
using System.Windows;

namespace DevEnv.Host.Infrastructure;

/// <summary>少量需要真实窗口 / 系统调用的宿主辅助。</summary>
public static class HostServices
{
    /// <summary>打开资源管理器并定位到指定文件（不存在时只打开所在目录）。</summary>
    public static void OpenFolder(string path)
    {
        try
        {
            var target = System.IO.File.Exists(path) ? path : Path.GetDirectoryName(path);
            if (string.IsNullOrWhiteSpace(target))
                return;
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = File.Exists(path) ? $"/select,\"{path}\"" : $"\"{target}\"",
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"无法打开目录：{ex.Message}", "燧岚开发盒子", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
