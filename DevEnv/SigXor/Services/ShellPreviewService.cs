using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using DevEnv.Core.SigXor;
using DevEnv.Core.SigXor.Toolkit;
using DevEnv.Host.SigXor.ViewModels;
using DevEnv.Host.SigXor.Views;
using DevEnv.Host.WebShell;

namespace DevEnv.Host.SigXor.Services;

/// <summary>
/// 空格预览：全局键盘钩子捕获空格；前台为资源管理器且焦点不在输入框时，
/// 读取选中文件并弹出 Quick Look 式浮窗。也可由命令行 / 托盘直接打开文件预览。
/// </summary>
public sealed class ShellPreviewService : IDisposable
{
    private readonly SettingsService _settings;
    private readonly BackupService _backup;
    private readonly Dispatcher _dispatcher;
    private readonly IDisposable _hotkeyRegistration;
    private readonly ExplorerSelectionService _selection = new();
    private readonly DesktopSelectionService _desktopSelection = new();
    private ShellPreviewViewModel? _viewModel;
    private ShellPreviewWindow? _window;
    /// <summary>最近一次预览的资源管理器选中项，用于区分「再按空格关闭」和「换了文件继续预览」。</summary>
    private string _lastSelectionKey = "";
    private bool _disposed;

    public ShellPreviewService(
        SettingsService settings,
        BackupService backup,
        Dispatcher dispatcher,
        GlobalHotkeyRouter router)
    {
        _settings = settings;
        _backup = backup;
        _dispatcher = dispatcher;
        _hotkeyRegistration = router.Register(100, OnKeyPressed, OnKeyReleased);
    }

    public bool IsPreviewVisible =>
        WebShellHost.IsPreviewVisible
        || _window is { IsVisible: true, WindowState: not WindowState.Minimized };

    /// <summary>
    /// 预览窗的空格 / Esc 是否仍该由我们处理：预览窗持有前台，或用户还在资源管理器里
    /// （保持「再按空格 / Esc 关闭预览」的习惯）。焦点落到其他应用后一律放行，
    /// 避免在别处打字或按 Esc 时把预览误关。
    /// </summary>
    private bool ShouldHandlePreviewCloseKey()
    {
        IntPtr foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero) return false;
        if (WebShellHost.IsPreviewVisible && foreground == WebShellHost.PreviewHandle)
            return true;
        if (_window is { IsVisible: true }
            && foreground == new WindowInteropHelper(_window).Handle)
        {
            return true;
        }

        // 资源管理器文件列表或桌面：空格 / Esc 由预览接管
        string? className = GetWindowClassName(foreground);
        if (!InputFocusClassifier.IsExplorerClass(className)
            && !InputFocusClassifier.IsDesktopClass(className))
        {
            return false;
        }

        // 焦点在资源管理器搜索框等输入控件里时，空格/Esc 属于输入，不拦截
        return !IsInputFocusOnTextBox(foreground);
    }

    private bool OnKeyPressed(int vkCode)
    {
        // 预览 / 关闭快捷键都是单键：带 Alt / Ctrl / Win 时放行给系统与 RegisterHotKey。
        // 否则低级键盘钩子会把 Alt + 空格（熔岩翻译）、Alt + Esc（切换窗口）这类组合键吞掉，
        // 表现为资源管理器 / 桌面里 Alt + 空格呼不出熔岩翻译。
        if (HasSystemModifier()) return false;

        // 文件夹预览的路径框等文本输入框需要正常输入空格，不把它当成关闭预览
        if (vkCode == VkSpace && IsPreviewVisible && _window?.IsTextInputFocused() == true)
            return false;

        PreviewSettings preview = _settings.Current.Preview;
        int closeKey = ShortcutDefinition.ToPreviewVirtualKey(
            preview.CloseShortcut, GlobalHotkeyService.VK_ESCAPE);
        int openKey = ShortcutDefinition.ToPreviewVirtualKey(
            preview.OpenShortcut, GlobalHotkeyService.VK_SPACE);

        if (vkCode == closeKey)
        {
            if (!IsPreviewVisible || !ShouldHandlePreviewCloseKey()) return false;
            _dispatcher.BeginInvoke(ClosePreview);
            return true;
        }

        if (vkCode != openKey) return false;

        // 浮窗已打开：预览窗持有前台或在资源管理器里时，再按预览键处理（吞掉按键，避免传给 Explorer）。
        // 失焦到其他应用后不拦截，预览键交给当前应用，避免在别处打字时预览被误关。
        // 编辑模式下同样放行，保证能输入预览键。
        if (IsPreviewVisible)
        {
            if (_window?.IsInEditMode() == true) return false;
            if (ShouldHandlePreviewCloseKey())
            {
                IntPtr current = GetForegroundWindow();
                if (WebShellHost.IsPreviewVisible && current == WebShellHost.PreviewHandle)
                {
                    _dispatcher.BeginInvoke(ClosePreview);
                    return true;
                }
                if (_window is { } window && current == new WindowInteropHelper(window).Handle)
                {
                    // 预览窗自己在前台：空格就是关闭
                    _dispatcher.BeginInvoke(ClosePreview);
                    return true;
                }

                // 焦点回到资源管理器：重新读取选中项。选中项没变才关闭，
                // 换了文件则把新文件加入历史并直接预览，不需要先关窗再按一次空格。
                IntPtr captured = current;
                _dispatcher.BeginInvoke(() => ShowPreviewFromExplorer(captured, toggleIfUnchanged: true));
                return true;
            }
        }

        IntPtr foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero) return false;
        string? className = GetWindowClassName(foreground);

        // 资源管理器或桌面：空格预览选中的文件
        if (InputFocusClassifier.IsExplorerClass(className)
            || InputFocusClassifier.IsDesktopClass(className))
        {
            if (IsInputFocusOnTextBox(foreground)) return false;
            IntPtr captured = foreground;
            _dispatcher.BeginInvoke(() => ShowPreviewFromExplorer(captured));
            return true;
        }

        return false;
    }

    private bool OnKeyReleased(int vkCode) => false;

    private async void ShowPreviewFromExplorer(IntPtr foreground, bool toggleIfUnchanged = false)
    {
        if (_disposed) return;

        bool onDesktop = InputFocusClassifier.IsDesktopClass(GetWindowClassName(foreground));
        IReadOnlyList<string> paths = ReadSelectedPaths(foreground, onDesktop);

        // Shell.Application 与桌面 ListView 在资源管理器忙（刚切目录、正在关闭窗口、
        // 选中项刚变化）时偶尔会读不到选中项，表现为按空格没反应。短暂重试两次，
        // 避免把瞬时失败当成「没有选中」。
        for (int attempt = 0; paths.Count == 0 && attempt < 2; attempt++)
        {
            await Task.Delay(80 * (attempt + 1));
            if (_disposed) return;
            paths = ReadSelectedPaths(foreground, onDesktop);
        }

        if (paths.Count == 0)
        {
            if (toggleIfUnchanged && IsPreviewVisible) ClosePreview();
            return;
        }

        if (toggleIfUnchanged && IsPreviewVisible && IsSelectionUnchanged(paths))
        {
            ClosePreview();
            return;
        }

        ShowPreviewForPaths(paths);
    }

    private IReadOnlyList<string> ReadSelectedPaths(IntPtr foreground, bool onDesktop)
    {
        try
        {
            return onDesktop
                ? _desktopSelection.GetSelectedFiles()
                : _selection.GetSelectedFiles(foreground);
        }
        catch
        {
            return [];
        }
    }

    /// <summary>资源管理器里的选中项是否仍是上一次预览的那一批（用于空格切换关闭）。</summary>
    private bool IsSelectionUnchanged(IReadOnlyList<string> paths)
    {
        if (WebShellHost.IsPreviewVisible
            && paths.Count > 0
            && string.Equals(
                paths[0],
                WebShellHost.PreviewPaths.FirstOrDefault(),
                StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (paths.Count == 1 && _viewModel?.Preview.CurrentFile is { } current
            && string.Equals(paths[0], current.FullPath, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return string.Equals(SelectionKey(paths), _lastSelectionKey, StringComparison.OrdinalIgnoreCase);
    }

    private static string SelectionKey(IEnumerable<string> paths) =>
        string.Join('\n', paths.OrderBy(p => p, StringComparer.OrdinalIgnoreCase));

    /// <summary>按路径列表打开预览浮窗（托盘「打开文件」、命令行参数、单例转发）。</summary>
    public void ShowPreviewForPaths(IEnumerable<string> paths, bool forceLegacy = false)
    {
        if (_disposed) return;

        var files = BuildEntries(paths);
        if (files.Count == 0) return;

        _lastSelectionKey = SelectionKey(files.Select(f => f.FullPath));
        if (WebShellHost.IsEnabled && !forceLegacy)
        {
            WebShellHost.ShowPreview(files.Select(f => f.FullPath));
            return;
        }

        bool wasOpen = _window is { IsVisible: true };
        bool wasVisible = IsPreviewVisible;
        ShellPreviewWindow window = EnsureWindow();

        // 窗口没关时把新文件追加到历史，之前预览过的文件仍可用 ← 返回；
        // 首次打开（或被用户关闭后重建）则重置历史。
        if (wasOpen)
            _viewModel!.AppendFiles(files);
        else
            _viewModel!.ResetFiles(files);

        _lastSelectionKey = SelectionKey(files.Select(f => f.FullPath));

        if (wasVisible)
        {
            // 已经打开时只刷新内容，不抢焦点，方便继续在资源管理器里选下一个文件
            window.Show();
            return;
        }

        // 被 Win+D / Win+↓ 最小化过时，Center 会先还原为 Normal，否则 Show 出来仍是
        // 任务栏里的最小化窗口，看起来就像空格预览没反应。
        Host.Infrastructure.CursorScreen.Center(window);
        window.Show();
        window.Activate();
    }

    /// <summary>
    /// 取得预览窗。用户可能用 Alt+F4 或任务栏菜单把浮窗真正关闭（而不是 Hide），
    /// 已关闭的 WPF Window 不能再 Show；这里丢弃旧窗口并重建，避免之后每次空格都抛异常。
    /// </summary>
    private ShellPreviewWindow EnsureWindow()
    {
        if (_window is not null) return _window;

        _viewModel ??= new ShellPreviewViewModel(_settings, _backup);
        var window = new ShellPreviewWindow { DataContext = _viewModel };
        window.Closed += OnWindowClosed;
        _window = window;
        return window;
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        if (sender is ShellPreviewWindow window)
            window.Closed -= OnWindowClosed;

        _window = null;
        _lastSelectionKey = "";

        if (_disposed) return;
        try { _viewModel?.DisposeContent(); } catch { /* 关闭路径不能抛 */ }
    }

    private static List<FileEntry> BuildEntries(IEnumerable<string> paths)
    {
        var files = new List<FileEntry>();
        foreach (string path in paths)
        {
            if (string.IsNullOrWhiteSpace(path)) continue;

            if (Directory.Exists(path))
            {
                var di = new DirectoryInfo(path);
                files.Add(new FileEntry
                {
                    Name = di.Name,
                    FullPath = di.FullName,
                    IsDirectory = true,
                    LastWriteTime = di.LastWriteTime,
                });
                continue;
            }

            if (!File.Exists(path)) continue;
            var fi = new FileInfo(path);
            files.Add(new FileEntry
            {
                Name = fi.Name,
                FullPath = fi.FullName,
                Length = fi.Length,
                LastWriteTime = fi.LastWriteTime,
                Kind = FileTypeDetector.Detect(fi.FullName),
            });
        }
        return files;
    }

    public void ClosePreview()
    {
        if (WebShellHost.IsPreviewVisible)
        {
            WebShellHost.ClosePreview();
            _lastSelectionKey = "";
            return;
        }
        if (_window is null) return;
        _window.Hide();
        _viewModel?.DisposeContent();
        _lastSelectionKey = "";
    }

    private static bool IsInputFocusOnTextBox(IntPtr window)
    {
        try
        {
            _ = GetWindowThreadProcessId(window, out uint processId);
            _ = processId;
            uint threadId = GetWindowThreadProcessId(window, out _);
            if (threadId == 0) return false;

            var info = new GUITHREADINFO { cbSize = (uint)Marshal.SizeOf<GUITHREADINFO>() };
            if (!GetGUIThreadInfo(threadId, ref info)) return false;
            if (info.hwndFocus == IntPtr.Zero) return false;

            string? focusClass = GetWindowClassName(info.hwndFocus);
            return InputFocusClassifier.IsLikelyInputControl(focusClass);
        }
        catch
        {
            return false;
        }
    }

    private static string? GetWindowClassName(IntPtr hwnd)
    {
        var sb = new StringBuilder(256);
        int len = GetClassName(hwnd, sb, sb.Capacity);
        return len == 0 ? null : sb.ToString();
    }

    /// <summary>Alt / Ctrl / Win 是否正被按住（预览键都要求单键，组合键交给系统与全局热键）。</summary>
    private static bool HasSystemModifier() =>
        IsKeyDown(VkMenu) || IsKeyDown(VkControl)
        || IsKeyDown(VkLWin) || IsKeyDown(VkRWin);

    private static bool IsKeyDown(int virtualKey) => (GetAsyncKeyState(virtualKey) & 0x8000) != 0;

    private const int VkSpace = 0x20;
    private const int VkControl = 0x11;
    private const int VkMenu = 0x12;
    private const int VkLWin = 0x5B;
    private const int VkRWin = 0x5C;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _hotkeyRegistration.Dispose();
        _viewModel?.DisposeContent();
        _window?.Close();
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO lpgui);

    [StructLayout(LayoutKind.Sequential)]
    private struct GUITHREADINFO
    {
        public uint cbSize;
        public uint flags;
        public IntPtr hwndActive;
        public IntPtr hwndFocus;
        public IntPtr hwndCapture;
        public IntPtr hwndMenuOwner;
        public IntPtr hwndMoveSize;
        public IntPtr hwndCaret;
        public RECT rcCaret;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }
}
