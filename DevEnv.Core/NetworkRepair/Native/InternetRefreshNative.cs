using System.Runtime.InteropServices;

namespace DevEnv.Core.NetworkRepair.Native;

/// <summary>
/// 通知 WinINET 立即重新加载 Internet 设置。改注册表里的 ProxyEnable / ProxyServer 后，
/// Edge、Chrome 与部分系统组件会继续使用进程内缓存的旧代理，需要这一下刷新才会生效。
/// </summary>
internal static class InternetRefreshNative
{
    private const int InternetOptionSettingsChanged = 39;
    private const int InternetOptionRefresh = 37;

    [DllImport("wininet.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool InternetSetOption(IntPtr hInternet, int dwOption, IntPtr lpBuffer, int dwBufferLength);

    /// <summary>广播设置变更并刷新当前进程的代理配置；失败不抛异常。</summary>
    public static void RefreshProxySettings()
    {
        try
        {
            InternetSetOption(IntPtr.Zero, InternetOptionSettingsChanged, IntPtr.Zero, 0);
            InternetSetOption(IntPtr.Zero, InternetOptionRefresh, IntPtr.Zero, 0);
        }
        catch
        {
            // 某些精简系统没有 wininet，调用失败时浏览器重启后同样能读到新设置
        }
    }
}