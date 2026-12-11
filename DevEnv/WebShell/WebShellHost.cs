using System.IO;
using System.Windows;
using System.Windows.Threading;
using DevEnv.Core;
using DevEnv.Host.Infrastructure;

namespace DevEnv.Host.WebShell;

/// <summary>
/// Vue 主窗口宿主：单实例、单 WebView2。托盘、热键、二次启动、DEVENV_START_PAGE
/// 都从这里打开；熔岩翻译也复用这个 WebView2 加载外部翻译站。
/// </summary>
public static class WebShellHost
{
    private static readonly TimeSpan StartMenuDismissDelay = TimeSpan.FromMilliseconds(120);

    private static WebShellWindow? _window;
    private static DispatcherTimer? _pendingOpenTimer;
    private static bool _enabled;

    /// <summary>主界面是否已启用 Vue 壳。2.0 起由 App 启动时固定启用。</summary>
    public static bool IsEnabled => _enabled;

    public static WebShellWindow? Window => _window;

    /// <summary>是否处于 SPA 文件预览模式。</summary>
    public static bool IsPreviewVisible => _window?.IsPreviewMode == true;

    /// <summary>预览窗口是否已经去掉原生标题栏（窗口按钮与拖拽由 Vue 负责）。</summary>
    public static bool IsPreviewFrameless => _window?.IsPreviewFrameless == true;

    /// <summary>主 WebView 当前是否停在外部翻译站。</summary>
    public static bool IsTranslatorMode => _window?.IsTranslatorMode == true;

    /// <summary>打开 / 关闭熔岩翻译；翻译站直接加载在主 WebView2 里。</summary>
    public static void ShowTranslator(TranslatorRequest request)
    {
        if (!request.Visible)
        {
            _window?.CloseTranslator();
            return;
        }
        EnsureWindow().OpenTranslator(request);
    }

    public static IntPtr PreviewHandle => _window?.PreviewHandle ?? IntPtr.Zero;

    public static IReadOnlyList<string> PreviewPaths => _window?.PreviewPaths ?? [];

    /// <summary>空格预览 / 文件关联：在主窗口内进入预览模式。</summary>
    public static void ShowPreview(IEnumerable<string> paths)
    {
        var list = paths
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Where(path => File.Exists(path) || Directory.Exists(path))
            .ToList();
        if (list.Count == 0)
            return;

        EnsureWindow().ShowPreview(list);
    }

    /// <summary>退出 SPA 预览模式，恢复窗口几何与置顶状态。</summary>
    public static void ClosePreview() => _window?.ExitPreviewMode();

    public static void Enable() => _enabled = true;

    /// <summary>启动后在后台把窗口与 SPA 预热好；失败由调用方记录，不阻塞启动。</summary>
    public static async Task PrewarmAsync(TimeSpan? timeout = null)
    {
        WebShellWindow window = EnsureWindow();
        window.Prewarm();
        await window.InitializeAsync().ConfigureAwait(true);
        await window.WaitUntilReadyAsync(timeout ?? TimeSpan.FromSeconds(20)).ConfigureAwait(true);
    }

    /// <summary>打开（或前置）主窗口。开始菜单在前台时先让它收起，避免压在 SPA 上面。</summary>
    public static void Open(string? route = null)
    {
        if (ShellStartMenu.DismissIfOpen())
        {
            ScheduleOpen(route);
            return;
        }

        OpenCore(route);
    }

    private static void ScheduleOpen(string? route)
    {
        CancelPendingOpen();
        var dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
        var timer = new DispatcherTimer(DispatcherPriority.Normal, dispatcher)
        {
            Interval = StartMenuDismissDelay,
        };
        _pendingOpenTimer = timer;
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (!ReferenceEquals(_pendingOpenTimer, timer))
                return;
            _pendingOpenTimer = null;
            OpenCore(route);
        };
        timer.Start();
    }

    private static void CancelPendingOpen()
    {
        _pendingOpenTimer?.Stop();
        _pendingOpenTimer = null;
    }

    private static void OpenCore(string? route)
    {
        CancelPendingOpen();
        WebShellWindow window = EnsureWindow();
        if (window.IsTranslatorMode)
        {
            // 翻译站占用主 WebView 时，显示主窗口统一回到 SPA（首页或指定路由）。
            window.SetRoute(route ?? "/");
        }
        else if (!string.IsNullOrWhiteSpace(route))
        {
            window.SetRoute(route);
        }
        window.ShowAndActivate();
    }

    /// <summary>退出流程调用：放行关闭并释放 WebView2。</summary>
    public static void Close()
    {
        CancelPendingOpen();
        WebShellWindow? window = _window;
        _window = null;
        if (window is null)
            return;

        try
        {
            window.PrepareForExit();
            window.Close();
        }
        catch
        {
            // 已在退出路径
        }
    }

    /// <summary>为将来文件预览/图标服务预留：登记一个允许 files.local 读取的文件。</summary>
    public static void AuthorizeFile(string path) => EnsureWindow().FileServer?.Authorize(path);

    /// <summary>把 DEVENV_START_PAGE 的旧页面 id 映射成 SPA 路由。</summary>
    public static string RouteForStartPage(string? pageId)
    {
        if (string.IsNullOrWhiteSpace(pageId))
            return "/";

        string id = pageId.Trim().TrimStart('/');
        if (id.Equals("devenv", StringComparison.OrdinalIgnoreCase)
            || id.Equals("lava", StringComparison.OrdinalIgnoreCase))
            return "/" + id.ToLowerInvariant();
        if (id.Equals("settings", StringComparison.OrdinalIgnoreCase))
            return "/settings";
        if (id.Equals("about", StringComparison.OrdinalIgnoreCase))
            return "/about";
        if (id.Equals("tools", StringComparison.OrdinalIgnoreCase)
            || id.Equals("builtin", StringComparison.OrdinalIgnoreCase)
            || id.Equals("utility", StringComparison.OrdinalIgnoreCase))
            return "/";
        if (ToolCatalog.IsTool(id))
            return "/tools/" + id;
        return "/";
    }

    private static WebShellWindow EnsureWindow()
    {
        if (_window is not null)
            return _window;

        var window = new WebShellWindow();
        window.Closed += (_, _) =>
        {
            var app = Application.Current;
            if (app is not null && ReferenceEquals(app.MainWindow, window))
                app.MainWindow = null;
        };
        _window = window;

        if (Application.Current is { } application)
            application.MainWindow = window;

        return window;
    }
}
