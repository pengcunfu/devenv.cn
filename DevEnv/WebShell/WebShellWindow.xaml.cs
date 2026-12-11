using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using DevEnv.Core.Services;
using DevEnv.Host.Infrastructure;
using DevEnv.Host.SigXor.Services;
using DevEnv.Host.Themes;
using DevEnv.Host.WebView;
using Microsoft.Web.WebView2.Core;
using WpfClipboard = System.Windows.Clipboard;
using WebView2 = Microsoft.Web.WebView2.Wpf.WebView2;

namespace DevEnv.Host.WebShell;

/// <summary>
/// 产品主窗口（Vue 壳）：Windows 原生标题栏 + 一个 WebView2。
/// 工具窗、设置、关于、剪贴板、文件预览都在 SPA 内路由；熔岩翻译复用同一个
/// WebView2 加载翻译站；截图 / OCR / 语音浮层保持原生。
/// </summary>
public partial class WebShellWindow : Window
{
    public const string AppHost = "devenv.local";
    public const string AppOrigin = "https://devenv.local";

    private readonly WebView2 _browser = new();
    private Task? _initializeTask;
    private WebShellBridge? _bridge;
    private WebResourceServer? _resources;
    private WinKeyDismissHook? _winKeyHook;
    private bool _initialized;
    private bool _environmentHeld;
    private bool _allowClose;
    private bool _prewarmed;
    private string? _pendingRoute;
    private string? _lastFailure;
    private IReadOnlyList<string> _previewPaths = [];
    private bool _previewMode;
    private bool _previewFrameless;
    private bool _previewWasVisible;
    private bool _previewSavedTopmost;
    private bool _previewSmall;
    private Rect _previewSavedBounds;
    private Rect _previewSmallSavedBounds;
    private HwndSource? _previewFrameSource;

    public WebShellWindow()
    {
        InitializeComponent();
        Width = LauncherGeometry.Width;
        Height = LauncherGeometry.Height;
        CursorScreen.Center(this);

        _browser.Visibility = Visibility.Collapsed;
        BrowserHost.Children.Add(_browser);

        // 与旧启动器一致：可见期间监听真实 Win 键按下，先把主窗口收起，
        // 让开始菜单正常浮出来；隐藏后立即卸载钩子。
        IsVisibleChanged += OnIsVisibleChanged;

        // 窗口句柄重建（DPI 切换等）后补回预览用的无边框样式与最大化修正。
        SourceInitialized += (_, _) =>
        {
            _previewFrameSource = null;
            if (_previewMode)
                ApplyPreviewFrame();
        };

        StateChanged += OnWindowStateChanged;
    }

    public event EventHandler? BridgeReady;

    internal WebShellBridge? Bridge => _bridge;

    internal WebResourceServer? FileServer => _resources;

    public bool IsBridgeReady => _bridge?.IsReady == true;

    public string? LastFailure => _lastFailure;

    public bool IsPreviewMode => _previewMode;

    /// <summary>预览模式是否已去掉原生标题栏（由 Vue 绘制窗口按钮与拖拽区）。</summary>
    public bool IsPreviewFrameless => _previewFrameless;

    public IReadOnlyList<string> PreviewPaths => _previewPaths;

    /// <summary>WebView2 控件本身是否可见（不是 CoreWebView2 surface 是否可截图）。</summary>
    public bool IsBrowserVisible => _browser.Visibility == Visibility.Visible;

    public IntPtr PreviewHandle => new WindowInteropHelper(this).Handle;

    /// <summary>进入预览模式：保存原几何/置顶状态，窗口按鼠标所在屏居中并置顶。</summary>
    public void ShowPreview(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
            return;

        if (!_previewMode)
        {
            _previewMode = true;
            _previewSmall = false;
            _previewWasVisible = IsVisible;
            _previewSavedTopmost = Topmost;
            _previewSavedBounds = IsVisible ? new Rect(Left, Top, Width, Height) : Rect.Empty;
        }
        else if (_previewSmall)
        {
            ExitPreviewSmall();
        }

        _previewPaths = paths.ToList();
        Topmost = true;
        WindowState = WindowState.Normal;
        Width = LauncherGeometry.Width;
        Height = LauncherGeometry.Height;
        if (!IsVisible)
        {
            CursorScreen.Center(this);
            Show();
        }
        else
        {
            CursorScreen.Center(this);
            Activate();
        }

        // 预览页自带标题栏与窗口按钮，去掉系统标题栏，免得出现两层窗口装饰。
        SetPreviewFrameless(true);
        SetRoute("/preview");
        _bridge?.PostPreviewOpen(_previewPaths);
        PostWindowState();
    }

    /// <summary>预览小窗：保存当前几何，置顶缩到鼠标所在屏右上角；再次调用还原。</summary>
    public bool TogglePreviewSmall()
    {
        if (!_previewMode)
            return false;

        if (_previewSmall)
        {
            ExitPreviewSmall();
            return false;
        }

        if (WindowState != WindowState.Normal)
            WindowState = WindowState.Normal;
        _previewSmall = true;
        _previewSmallSavedBounds = new Rect(Left, Top, Width, Height);
        var area = CursorScreen.GetWorkAreaDip();
        double width = Math.Min(560, Math.Max(360, area.Width - 32));
        double height = Math.Min(420, Math.Max(260, area.Height - 32));
        Width = width;
        Height = height;
        Left = area.Left + area.Width - width - 16;
        Top = area.Top + 16;
        Topmost = true;
        return true;
    }

    private void ExitPreviewSmall()
    {
        if (!_previewSmall)
            return;

        _previewSmall = false;
        if (!_previewSmallSavedBounds.IsEmpty)
        {
            Left = _previewSmallSavedBounds.Left;
            Top = _previewSmallSavedBounds.Top;
            Width = _previewSmallSavedBounds.Width;
            Height = _previewSmallSavedBounds.Height;
        }
    }

    /// <summary>退出预览模式：恢复原几何、标题栏、置顶状态与可见性，并通知 SPA 返回。</summary>
    public void ExitPreviewMode()
    {
        if (!_previewMode)
            return;

        ExitPreviewSmall();
        _previewMode = false;
        if (WindowState != WindowState.Normal)
            WindowState = WindowState.Normal;
        SetPreviewFrameless(false);
        Topmost = _previewSavedTopmost;
        if (!_previewSavedBounds.IsEmpty)
        {
            Left = _previewSavedBounds.Left;
            Top = _previewSavedBounds.Top;
            Width = _previewSavedBounds.Width;
            Height = _previewSavedBounds.Height;
        }

        _previewPaths = [];
        _bridge?.PostPreviewClosed();
        PostWindowState();
        if (!_previewWasVisible)
            Hide();
    }

    /// <summary>Vue 标题栏按钮：最小化主窗口。</summary>
    public void MinimizeWindow() => WindowState = WindowState.Minimized;

    /// <summary>Vue 标题栏按钮：在最大化与还原之间切换，返回切换后的状态。</summary>
    public bool ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
        return WindowState == WindowState.Maximized;
    }

    /// <summary>
    /// Vue 标题栏拖拽：交回系统完成移动循环，保证跟手、支持贴边与最大化还原。
    /// 由 bridge 在 RPC 返回后调度，避免消息处理期间进入模态循环。
    /// </summary>
    public void BeginWindowDrag()
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
            return;

        ReleaseCapture();
        _ = SendMessage(hwnd, WM_NCLBUTTONDOWN, HTCAPTION, IntPtr.Zero);
    }

    private void SetPreviewFrameless(bool frameless)
    {
        _previewFrameless = frameless;
        ApplyPreviewFrame();
    }

    /// <summary>
    /// 预览模式切换系统标题栏。直接改 WS_CAPTION 而不是 WindowStyle，避免 WPF 重建窗口
    /// 导致 WebView2 重新初始化；WS_THICKFRAME 保留，窗口仍可拖动边缘缩放。
    /// </summary>
    private void ApplyPreviewFrame()
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
            return;

        int style = GetWindowLong(hwnd, GWL_STYLE);
        bool hasCaption = (style & WS_CAPTION) == WS_CAPTION;
        if (hasCaption != _previewFrameless)
        {
            UpdatePreviewMaximizeHook(hwnd);
            return;
        }

        style = _previewFrameless ? style & ~WS_CAPTION : style | WS_CAPTION;
        _ = SetWindowLong(hwnd, GWL_STYLE, style);
        _ = SetWindowPos(
            hwnd,
            IntPtr.Zero,
            0,
            0,
            0,
            0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
        UpdatePreviewMaximizeHook(hwnd);
    }

    /// <summary>
    /// 去掉 WS_CAPTION 后系统按整块屏幕最大化，会盖住任务栏；预览模式下自己按工作区
    /// 修正 WM_GETMINMAXINFO，并保留 WS_THICKFRAME 的不可见边框。
    /// </summary>
    private void UpdatePreviewMaximizeHook(IntPtr hwnd)
    {
        if (_previewFrameless)
        {
            if (_previewFrameSource?.Handle == hwnd)
                return;
            if (_previewFrameSource is not null)
            {
                try
                {
                    _previewFrameSource.RemoveHook(OnPreviewMessage);
                }
                catch
                {
                    // 旧句柄已销毁
                }
                _previewFrameSource = null;
            }

            _previewFrameSource = HwndSource.FromHwnd(hwnd);
            _previewFrameSource?.AddHook(OnPreviewMessage);
        }
        else if (_previewFrameSource is not null)
        {
            try
            {
                _previewFrameSource.RemoveHook(OnPreviewMessage);
            }
            catch
            {
                // 旧句柄已销毁
            }
            _previewFrameSource = null;
        }
    }

    private IntPtr OnPreviewMessage(
        IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WM_GETMINMAXINFO)
            return IntPtr.Zero;

        try
        {
            IntPtr monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            if (monitor == IntPtr.Zero)
                return IntPtr.Zero;

            var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfo(monitor, ref info))
                return IntPtr.Zero;

            uint dpi = GetDpiForWindow(hwnd);
            int frameX = GetSystemMetricsForDpi(SM_CXSIZEFRAME, dpi)
                + GetSystemMetricsForDpi(SM_CXPADDEDBORDER, dpi);
            int frameY = GetSystemMetricsForDpi(SM_CYSIZEFRAME, dpi)
                + GetSystemMetricsForDpi(SM_CXPADDEDBORDER, dpi);

            var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
            mmi.ptMaxPosition.X = info.rcWork.Left - frameX;
            mmi.ptMaxPosition.Y = info.rcWork.Top - frameY;
            mmi.ptMaxSize.X = info.rcWork.Right - info.rcWork.Left + frameX * 2;
            mmi.ptMaxSize.Y = info.rcWork.Bottom - info.rcWork.Top + frameY * 2;
            Marshal.StructureToPtr(mmi, lParam, false);
            handled = true;
        }
        catch
        {
            // 旧系统缺少 GetSystemMetricsForDpi 时保持系统默认最大化
        }

        return IntPtr.Zero;
    }

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        if (_previewMode)
            ApplyPreviewFrame();
        PostWindowState();
    }

    private void PostWindowState()
    {
        _bridge?.PostEvent("window.stateChanged", new
        {
            state = WindowState switch
            {
                WindowState.Minimized => "minimized",
                WindowState.Maximized => "maximized",
                _ => "normal",
            },
            maximized = WindowState == WindowState.Maximized,
        });
    }

    /// <summary>初始化 WebView2、映射 SPA 资源并导航。可重复调用。</summary>
    public Task InitializeAsync() => _initializeTask ??= InitializeCoreAsync();

    public async Task WaitUntilReadyAsync(TimeSpan timeout)
    {
        await InitializeAsync().ConfigureAwait(true);
        if (_bridge is null)
            throw new InvalidOperationException(_lastFailure ?? "WebView2 尚未初始化");
        await _bridge.Ready.WaitAsync(timeout).ConfigureAwait(true);
    }

    /// <summary>在内存里完成一次布局与首帧，之后 Show 不再临时创建。</summary>
    public void Prewarm()
    {
        if (_prewarmed || IsVisible)
            return;

        _prewarmed = true;
        bool showActivated = ShowActivated;
        try
        {
            ShowActivated = false;
            Opacity = 0;
            Show();
            UpdateLayout();
            Dispatcher.Invoke(new Action(() => { }), System.Windows.Threading.DispatcherPriority.Render);
        }
        catch
        {
            // 预热失败不影响正常打开，只是首帧慢一点
        }
        finally
        {
            Hide();
            Opacity = 1;
            ShowActivated = showActivated;
        }
    }

    public void ShowAndActivate()
    {
        if (!IsVisible)
            CursorScreen.CenterIfHidden(this);
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;

        // 预热路径会把 Opacity 临时设为 0；显式复位，避免极端情况下窗口以透明状态显示。
        Opacity = 1;
        Show();
        Activate();
        try
        {
            WindowPlacement.ForceForeground(this);
        }
        catch
        {
            // 抢前台失败时保持普通激活即可
        }

        // WebView2 在隐藏预热后重新显示时偶尔不重绘，主动触发一次合成。
        _ = Dispatcher.BeginInvoke(new Action(() =>
        {
            InvalidateVisual();
            _browser.InvalidateVisual();
            UpdateLayout();
        }), System.Windows.Threading.DispatcherPriority.Render);
    }

    /// <summary>切换 SPA 路由（#/settings 等）。桥接未就绪时先记住，ready 后再执行。</summary>
    public void SetRoute(string? route)
    {
        if (string.IsNullOrWhiteSpace(route))
            return;

        string normalized = route.StartsWith('/') ? route : "/" + route;

        // 主 WebView 正在外部翻译站时 SPA 已被卸载，改成整页导航回应用。
        if (_translatorMode)
        {
            ReturnToApp(normalized);
            return;
        }

        _pendingRoute = normalized;

        if (_bridge?.IsReady == true)
        {
            ExecuteSetRoute(normalized);
            _pendingRoute = null;
        }
        else if (_initialized && _browser.CoreWebView2 is not null)
        {
            // 页面已经加载但 handshake 尚未完成：先改 hash，SPA 会自己切路由
            string json = JsonSerializer.Serialize(normalized);
            _ = _browser.CoreWebView2.ExecuteScriptAsync($"location.hash = {json};");
        }
    }

    public async Task<string> ExecuteScriptAsync(string script)
    {
        await InitializeAsync().ConfigureAwait(true);
        CoreWebView2 core = _browser.CoreWebView2
            ?? throw new InvalidOperationException("WebView2 尚未初始化");
        return await core.ExecuteScriptAsync(script).ConfigureAwait(true);
    }

    /// <summary>自检用：把 WebView2 当前画面保存为 PNG。</summary>
    public async Task CapturePreviewAsync(string filePath)
    {
        await InitializeAsync().ConfigureAwait(true);
        CoreWebView2 core = _browser.CoreWebView2
            ?? throw new InvalidOperationException("WebView2 尚未初始化");
        await using FileStream stream = File.Create(filePath);
        await core.CapturePreviewAsync(
            CoreWebView2CapturePreviewImageFormat.Png, stream).ConfigureAwait(true);
    }

    /// <summary>退出流程放行关闭；平时关闭只隐藏到托盘。</summary>
    public void PrepareForExit() => _allowClose = true;

    /// <summary>启动失败时把原生错误面板显示出来，避免 WebView2 未就绪时只剩白窗。</summary>
    public void ShowStartupFailure(string title, string detail) => ShowFailure(title, detail);

    private async Task InitializeCoreAsync()
    {
        try
        {
            try
            {
                string? version = CoreWebView2Environment.GetAvailableBrowserVersionString();
                if (string.IsNullOrWhiteSpace(version))
                    throw new InvalidOperationException(
                        "未检测到 Microsoft Edge WebView2 Runtime。请点击「安装 WebView2」，安装后重新启动。");
            }
            catch (Exception ex)
            {
                ShowFailure(
                    "缺少 WebView2 Runtime",
                    $"{ex.Message}\n\n请点击「安装 WebView2」下载并安装 Evergreen Runtime 后重试。");
                throw;
            }

            CoreWebView2Environment environment = await WebView2EnvironmentFactory.GetSharedAsync()
                .ConfigureAwait(true);
            Task ensureTask = _browser.EnsureCoreWebView2Async(environment);
            Task completed = await Task.WhenAny(ensureTask, Task.Delay(TimeSpan.FromSeconds(8)))
                .ConfigureAwait(true);
            if (!ReferenceEquals(completed, ensureTask))
            {
                throw new TimeoutException(
                    "WebView2 初始化超时（8 秒）。可能有另一个 燧岚开发盒子 实例占用 WebView2 用户数据目录，"
                    + "或 WebView2 Runtime 异常。请结束所有 燧岚开发盒子 进程后重试。");
            }
            await ensureTask.ConfigureAwait(true);

            CoreWebView2 core = _browser.CoreWebView2
                ?? throw new InvalidOperationException("WebView2 核心未就绪");
            WebView2EnvironmentFactory.AddRef();
            _environmentHeld = true;

            ConfigureCore(core);

            _resources = new WebResourceServer(environment);
            _resources.Attach(core);

            _bridge = new WebShellBridge(core, this);
            _bridge.Attach();
            _ = _bridge.Ready.ContinueWith(
                _ => Dispatcher.BeginInvoke(new Action(OnBridgeReady)),
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnRanToCompletion,
                TaskScheduler.Default);

            core.SetVirtualHostNameToFolderMapping(
                AppHost,
                WebUiAssets.Root,
                CoreWebView2HostResourceAccessKind.Allow);

            _initialized = true;
            _browser.Visibility = Visibility.Visible;
            BrowserHost.Visibility = Visibility.Visible;
            Placeholder.Visibility = Visibility.Collapsed;
            core.Navigate(BuildUrl(_pendingRoute));
        }
        catch (Exception ex)
        {
            ShowFailure("Vue 界面启动失败", ex);
            throw;
        }
    }

    private void ConfigureCore(CoreWebView2 core)
    {
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreDevToolsEnabled = Debugger.IsAttached
            || string.Equals(Environment.GetEnvironmentVariable("DEVENV_WEBUI_DEVTOOLS"), "1", StringComparison.Ordinal);
        core.Settings.AreDefaultContextMenusEnabled = true;
        core.Settings.IsZoomControlEnabled = false;
        core.Settings.IsPasswordAutosaveEnabled = false;
        core.Settings.IsGeneralAutofillEnabled = false;
        core.Settings.AreHostObjectsAllowed = false;
        core.Settings.IsSwipeNavigationEnabled = false;
        core.Settings.IsPinchZoomEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = true;

        core.NavigationStarting += OnNavigationStarting;
        core.NavigationCompleted += OnNavigationCompleted;
        core.NewWindowRequested += OnNewWindowRequested;
        core.ProcessFailed += OnProcessFailed;
        core.DownloadStarting += (_, e) => e.Cancel = true;
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(e.Uri)
            || string.Equals(e.Uri, "about:blank", StringComparison.OrdinalIgnoreCase))
            return;

        if (IsAppUri(e.Uri))
        {
            // 回到应用页面即退出翻译模式，SPA 重新接管整页。
            _translatorMode = false;
            _pendingTranslatorText = null;
            return;
        }

        // 翻译模式允许在站点内继续跳转（登录、语言切换等），其余外链仍交给默认浏览器。
        if (_translatorMode && IsHttpUri(e.Uri))
            return;

        e.Cancel = true;
        TryOpenExternal(e.Uri);
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (_translatorMode && !IsAppUri(_browser.CoreWebView2?.Source ?? ""))
        {
            if (e.IsSuccess)
            {
                _ = OnTranslatorPageLoadedAsync();
            }
            else if (e.WebErrorStatus is not (
                CoreWebView2WebErrorStatus.ConnectionAborted
                or CoreWebView2WebErrorStatus.OperationCanceled))
            {
                // 翻译站打不开时回到主界面，避免停在无法返回的错误页。
                ReturnToApp("/");
            }
            return;
        }

        if (e.IsSuccess)
        {
            // 导航成功时清掉上一次失败面板，翻译站长跳转 / 刷新后界面能正常恢复。
            if (_lastFailure is not null)
            {
                _lastFailure = null;
                FailurePanel.Visibility = Visibility.Collapsed;
                BrowserHost.Visibility = Visibility.Visible;
                _browser.Visibility = Visibility.Visible;
            }
            return;
        }

        // 被新导航顶替时 Chromium 会报 ConnectionAborted / OperationCanceled，属于正常现象。
        if (e.WebErrorStatus is CoreWebView2WebErrorStatus.ConnectionAborted
            or CoreWebView2WebErrorStatus.OperationCanceled)
            return;
        if (_lastFailure is not null)
            return;
        ShowFailure("Vue 界面加载失败", $"WebErrorStatus: {e.WebErrorStatus}");
    }

    private static void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        TryOpenExternal(e.Uri);
    }

    private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
                ShowFailure("Vue 界面引擎已退出", "WebView2 浏览器进程退出，请关闭后重试。");
        }));
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _ = InitializeAsync();
    }

    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible)
        {
            _winKeyHook ??= new WinKeyDismissHook(Dispatcher);
            _winKeyHook.WindowsKeyPressed -= OnWindowsKeyPressed;
            _winKeyHook.WindowsKeyPressed += OnWindowsKeyPressed;
            _winKeyHook.Install();
        }
        else
        {
            if (_winKeyHook is null)
                return;
            _winKeyHook.WindowsKeyPressed -= OnWindowsKeyPressed;
            _winKeyHook.Uninstall();
        }
    }

    private void OnWindowsKeyPressed()
    {
        // 只收起主窗口，不拦截 Win 键本身；开始菜单照常打开。
        Hide();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_allowClose)
            return;
        e.Cancel = true;
        Hide();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _winKeyHook?.Dispose();
        _winKeyHook = null;

        _resources?.Dispose();
        _resources = null;

        _bridge?.Dispose();
        _bridge = null;

        try
        {
            _browser.Dispose();
        }
        catch
        {
            // 进程退出路径
        }

        if (_environmentHeld)
        {
            _environmentHeld = false;
            WebView2EnvironmentFactory.Release();
        }
    }

    private void OnBridgeReady()
    {
        BridgeReady?.Invoke(this, EventArgs.Empty);
        if (_previewMode && _previewPaths.Count > 0)
            _bridge?.PostPreviewOpen(_previewPaths);
        if (_pendingRoute is { } route)
        {
            ExecuteSetRoute(route);
            _pendingRoute = null;
        }
    }

    private void ExecuteSetRoute(string route)
    {
        if (_browser.CoreWebView2 is null)
            return;

        string json = JsonSerializer.Serialize(route);
        _ = _browser.CoreWebView2.ExecuteScriptAsync(
            $"window.__devenvSetRoute && window.__devenvSetRoute({json});");
    }

    private static string BuildUrl(string? route)
    {
        string? devUrl = Environment.GetEnvironmentVariable("DEVENV_WEBUI_URL");
        string baseUrl = string.IsNullOrWhiteSpace(devUrl)
            ? AppOrigin + "/index.html"
            : devUrl.TrimEnd('/');

        if (string.IsNullOrWhiteSpace(route))
            return baseUrl;
        return baseUrl + "#" + (route.StartsWith('/') ? route : "/" + route);
    }

    private static bool IsAppUri(string uri)
    {
        if (uri.StartsWith(AppOrigin, StringComparison.OrdinalIgnoreCase))
            return true;

        string? devUrl = Environment.GetEnvironmentVariable("DEVENV_WEBUI_URL");
        return !string.IsNullOrWhiteSpace(devUrl)
            && uri.StartsWith(devUrl.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsHttpUri(string uri) =>
        uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
        || uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase);

    private static void TryOpenExternal(string? uri)
    {
        if (!Uri.TryCreate(uri, UriKind.Absolute, out Uri? target))
            return;
        if (target.Scheme is not ("http" or "https" or "mailto"))
            return;

        try
        {
            Process.Start(new ProcessStartInfo(target.AbsoluteUri) { UseShellExecute = true });
        }
        catch
        {
            // 默认浏览器打不开时忽略
        }
    }

    private void ShowFailure(string title, object detail)
    {
        string text = detail.ToString() ?? "";
        _lastFailure = $"{title}: {text}";
        WebShellBridge.LogError(_lastFailure, "WebShellWindow");
        try
        {
            FailureTitle.Text = title;
            FailureDetail.Text = text;
            FailurePanel.Visibility = Visibility.Visible;
            _browser.Visibility = Visibility.Collapsed;
            BrowserHost.Visibility = Visibility.Collapsed;
            Placeholder.Visibility = Visibility.Collapsed;
        }
        catch
        {
            // 窗口已销毁
        }
    }

    private void OnCopyFailure(object sender, RoutedEventArgs e)
    {
        try
        {
            WpfClipboard.SetText(_lastFailure ?? "没有错误信息");
        }
        catch
        {
            // 剪贴板被占用
        }
    }

    private void OnOpenLogFolder(object sender, RoutedEventArgs e)
    {
        try
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DevEnv");
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
        }
        catch
        {
            // ignore
        }
    }

    private void OnDownloadWebView2(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(
                "https://go.microsoft.com/fwlink/p/?LinkId=2124703")
            {
                UseShellExecute = true,
            });
        }
        catch
        {
            // 默认浏览器打不开时忽略
        }
    }

    private const int GWL_STYLE = -16;
    private const int WS_CAPTION = 0x00C00000;
    private const int SWP_NOSIZE = 0x0001;
    private const int SWP_NOMOVE = 0x0002;
    private const int SWP_NOZORDER = 0x0004;
    private const int SWP_NOACTIVATE = 0x0010;
    private const int SWP_FRAMECHANGED = 0x0020;
    private const int WM_NCLBUTTONDOWN = 0x00A1;
    private const int WM_GETMINMAXINFO = 0x0024;
    private const int HTCAPTION = 2;
    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const int SM_CXSIZEFRAME = 32;
    private const int SM_CYSIZEFRAME = 33;
    private const int SM_CXPADDEDBORDER = 92;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int x,
        int y,
        int cx,
        int cy,
        uint uFlags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetricsForDpi(int nIndex, uint dpi);
}
