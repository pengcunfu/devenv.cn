using System.Runtime.InteropServices;

namespace DevEnv.Host.SigXor.Services;

/// <summary>
/// 通过 Shell.Application COM 获取资源管理器窗口当前选中的文件。
///
/// Windows 11 起资源管理器支持多标签：一个顶层窗口（同一 HWND）在集合里对应
/// 多个 ShellBrowserWindow（按标签页顺序排列），每个标签页都有自己的选中项。
/// 只按 HWND 取第一个会永远读第一个标签页，所以这里先从 z 序找出当前标签页的
/// 宿主窗口（ShellTabWindowClass），再用 IShellBrowser.GetWindow 匹配到对应标签页。
/// </summary>
public sealed class ExplorerSelectionService
{
    public List<string> GetSelectedFiles(IntPtr explorerHwnd)
    {
        var result = new List<string>();
        try
        {
            Type? shellType = Type.GetTypeFromProgID("Shell.Application");
            if (shellType is null) return result;

            dynamic shell = Activator.CreateInstance(shellType, true)!;
            dynamic windows = shell.Windows();
            int windowCount = windows.Count;

            IntPtr activeTab = FindActiveTabHost(explorerHwnd);
            object? activeWindow = null;
            object? firstWindow = null;

            for (int i = 0; i < windowCount; i++)
            {
                try
                {
                    dynamic window = windows.Item(i);
                    if ((int)window.HWND != explorerHwnd.ToInt32()) continue;

                    object candidate = (object)window;
                    firstWindow ??= candidate;

                    IntPtr tabHost = GetTabHost(candidate);
                    bool isActive = activeTab != IntPtr.Zero
                        ? tabHost == activeTab
                        : tabHost == IntPtr.Zero || tabHost == explorerHwnd;
                    if (!isActive) continue;

                    activeWindow = candidate;
                    break;
                }
                catch
                {
                    // 单个窗口读不到（正在关闭、IE / 第三方宿主、权限不足）时跳过，
                    // 不能让它中断整个枚举：目标窗口排在它后面时就会偶发读不到选中项。
                }
            }

            // 识别不出活动标签页（老系统 / 宿主窗口取不到）时退回第一个匹配窗口。
            if ((activeWindow ?? firstWindow) is not { } target) return result;

            dynamic chosen = target;
            dynamic folder = chosen.Document;
            if (folder is null) return result;
            dynamic items = folder.SelectedItems();
            int itemCount = items.Count;
            for (int j = 0; j < itemCount; j++)
            {
                string? path = items.Item(j).Path as string;
                if (!string.IsNullOrWhiteSpace(path)) result.Add(path);
            }
        }
        catch
        {
            // Shell COM 访问失败（如权限 / 非 Explorer 窗口）时返回空列表
        }
        return result;
    }

    /// <summary>
    /// z 序最靠前的 ShellTabWindowClass 就是当前标签页的宿主窗口
    /// （Windows 11 每个标签页各有一个，切换标签页时被抬到最上面）。
    /// </summary>
    private static IntPtr FindActiveTabHost(IntPtr explorerHwnd)
    {
        try
        {
            for (IntPtr child = GetWindow(explorerHwnd, GwChild);
                 child != IntPtr.Zero;
                 child = GetWindow(child, GwHwndNext))
            {
                if (GetWindowClassName(child) == "ShellTabWindowClass")
                    return child;
            }
        }
        catch
        {
            // 没有标签页宿主时按单窗口处理
        }
        return IntPtr.Zero;
    }

    /// <summary>标签页对象对应的宿主窗口（Win11 多标签时每个标签一个 ShellTabWindowClass）。</summary>
    private static IntPtr GetTabHost(object shellWindow)
    {
        try
        {
            if (shellWindow is not IServiceProvider provider) return IntPtr.Zero;

            Guid service = SidTopLevelBrowser;
            Guid iid = IidShellBrowser;
            provider.QueryService(ref service, ref iid, out object shellBrowserObject);
            if (shellBrowserObject is not IShellBrowser browser) return IntPtr.Zero;

            browser.GetWindow(out IntPtr hwnd);
            return hwnd;
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    private static string? GetWindowClassName(IntPtr hwnd)
    {
        var buffer = new System.Text.StringBuilder(64);
        return GetClassName(hwnd, buffer, buffer.Capacity) == 0 ? null : buffer.ToString();
    }

    private const uint GwChild = 5;
    private const uint GwHwndNext = 2;

    private static readonly Guid SidTopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");
    private static readonly Guid IidShellBrowser = new("000214E2-0000-0000-C000-000000000046");

    [ComImport]
    [Guid("6D5140C1-7436-11CE-8034-00AA006009FA")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IServiceProvider
    {
        void QueryService(
            ref Guid guidService,
            ref Guid riid,
            [MarshalAs(UnmanagedType.Interface)] out object ppvObject);
    }

    /// <summary>只需要 IOleWindow::GetWindow（vtable 第 0 位），其余成员不声明。</summary>
    [ComImport]
    [Guid("000214E2-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellBrowser
    {
        [PreserveSig]
        int GetWindow(out IntPtr phwnd);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder lpClassName, int nMaxCount);
}
