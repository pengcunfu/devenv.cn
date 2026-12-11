using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using DevEnv.Core;
using DevEnv.Core.ArpGuard.Services;
using DevEnv.Core.Input;
using DevEnv.Core.Services;
using DevEnv.Core.LavaEnv.Services;
using DevEnv.Core.NetworkRepair.Services;
using DevEnv.Core.Updates;
using DevEnv.Host.Infrastructure;
using DevEnv.Host.SigXor;
using DevEnv.Host.SigXor.Diagnostics;
using DevEnv.Host.Themes;
using DevEnv.Host.Views;
using DevEnv.Host.WebShell;
using DevEnv.Host.Windows;
using Forms = System.Windows.Forms;
using WpfClipboard = System.Windows.Clipboard;

namespace DevEnv.Host;

/// <summary>
/// 应用入口：单实例、托盘、全局热键、剪贴板轮询都在这里装配。
/// 关闭主窗只是隐藏（进托盘），只有显式退出或 Velopack 更新才真正 Shutdown。
/// </summary>
public partial class App : System.Windows.Application
{
    /// <summary>仅用于 RegisterHotKey 的消息窗口，不承载任何功能页面。</summary>
    private HwndSource? _hotkeySource;

    private TrayIconHost? _tray;
    private GlobalHotkeys? _hotkeys;
    private HwndSourceHook? _hotkeyHook;
    private ClipboardWatcher? _clipboardWatcher;
    private TranslatorWindow? _translatorWindow;
    private ClipboardWindow? _clipboardWindow;
    private SigXorHost? _sigXor;
    private bool _exiting;
    private bool _webUiMode;

    /// <summary>WebUI bridge 读取 SigXor 设置 / 语音服务状态用的模块入口。</summary>
    internal SigXorHost? SigXorModule => _sigXor;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        StartupTrace.Mark("App.OnStartup");

        DispatcherUnhandledException += OnUnhandledException;
        // 后台线程异常不走 Dispatcher，之前会静默结束进程，这里也落盘一份。
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            WriteCrashLog(args.ExceptionObject as Exception, "AppDomain");
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            WriteCrashLog(args.Exception, "Task");
            args.SetObserved();
        };

        // SigXor 模块自检探针：独立进程跑完检查即退出，不进单例、不建窗口。
        // 用法见 SigXorDiagnostics 的说明。
        int checkIndex = Array.FindIndex(e.Args, a =>
            string.Equals(a, SigXorDiagnostics.Argument, StringComparison.OrdinalIgnoreCase));
        if (checkIndex >= 0)
        {
            string report = checkIndex + 1 < e.Args.Length ? e.Args[checkIndex + 1] : "";
            RunSigXorDiagnosticsAsync(report);
            return;
        }

        int smokeIndex = Array.FindIndex(e.Args, a =>
            string.Equals(a, SigXorSmokeProbe.Argument, StringComparison.OrdinalIgnoreCase));
        if (smokeIndex >= 0)
        {
            string report = smokeIndex + 1 < e.Args.Length ? e.Args[smokeIndex + 1] : "";
            Shutdown(SigXorSmokeProbe.Run(
                string.IsNullOrWhiteSpace(report) ? [] : [report]));
            return;
        }

        int previewIndex = Array.FindIndex(e.Args, a =>
            string.Equals(a, SigXorPreviewProbe.Argument, StringComparison.OrdinalIgnoreCase));
        if (previewIndex >= 0)
        {
            string report = previewIndex + 1 < e.Args.Length ? e.Args[previewIndex + 1] : "";
            RunSigXorPreviewProbeAsync(report);
            return;
        }

        int themeIndex = Array.FindIndex(e.Args, a =>
            string.Equals(a, SigXorThemeProbe.Argument, StringComparison.OrdinalIgnoreCase));
        if (themeIndex >= 0)
        {
            string report = themeIndex + 1 < e.Args.Length ? e.Args[themeIndex + 1] : "";
            Shutdown(SigXorThemeProbe.Run(
                string.IsNullOrWhiteSpace(report) ? [] : [report]));
            return;
        }

        // 合并后的设置对话框探针：验证「常规」「快捷键」「语音与截屏」「服务与模型」四个页签
        int settingsIndex = Array.FindIndex(e.Args, a =>
            string.Equals(a, SettingsDialogProbe.Argument, StringComparison.OrdinalIgnoreCase));
        if (settingsIndex >= 0)
        {
            string report = settingsIndex + 1 < e.Args.Length ? e.Args[settingsIndex + 1] : "";
            Shutdown(SettingsDialogProbe.Run(
                string.IsNullOrWhiteSpace(report) ? [] : [report]));
            return;
        }

        // 启动器自检：菜单栏、内置工具网格与基本窗口交互能加载，没有数据绑定错误
        int shortcutsIndex = Array.FindIndex(e.Args, a =>
            string.Equals(a, ShortcutLauncherProbe.Argument, StringComparison.OrdinalIgnoreCase));
        if (shortcutsIndex >= 0)
        {
            string report = shortcutsIndex + 1 < e.Args.Length ? e.Args[shortcutsIndex + 1] : "";
            Shutdown(ShortcutLauncherProbe.Run(string.IsNullOrWhiteSpace(report) ? [] : [report]));
            return;
        }

        // 主窗口拆分自检：开发窗口与监控窗口各自加载、导航互不影响
        int windowsIndex = Array.FindIndex(e.Args, a =>
            string.Equals(a, MainWindowProbe.Argument, StringComparison.OrdinalIgnoreCase));
        if (windowsIndex >= 0)
        {
            string report = windowsIndex + 1 < e.Args.Length ? e.Args[windowsIndex + 1] : "";
            Shutdown(MainWindowProbe.Run(string.IsNullOrWhiteSpace(report) ? [] : [report]));
            return;
        }

        // 断网修复自检：只读检测 + 工具窗加载 + 自动诊断
        int netRepairCheckIndex = Array.FindIndex(e.Args, a =>
            string.Equals(a, NetworkRepairProbe.Argument, StringComparison.OrdinalIgnoreCase));
        if (netRepairCheckIndex >= 0)
        {
            string report = netRepairCheckIndex + 1 < e.Args.Length ? e.Args[netRepairCheckIndex + 1] : "";
            Shutdown(NetworkRepairProbe.Run(string.IsNullOrWhiteSpace(report) ? [] : [report]));
            return;
        }

        // ARP 防护自检：工具窗加载、ARP 表读取、页签切换与数据绑定
        int arpCheckIndex = Array.FindIndex(e.Args, a =>
            string.Equals(a, ArpGuardProbe.Argument, StringComparison.OrdinalIgnoreCase));
        if (arpCheckIndex >= 0)
        {
            string report = arpCheckIndex + 1 < e.Args.Length ? e.Args[arpCheckIndex + 1] : "";
            Shutdown(ArpGuardProbe.Run(string.IsNullOrWhiteSpace(report) ? [] : [report]));
            return;
        }

        // Vue 单页壳自检：窗口 / Bridge / 菜单 / 设置 / 主题 / RPC 往返
        int webUiCheckIndex = Array.FindIndex(e.Args, a =>
            string.Equals(a, WebShellProbe.Argument, StringComparison.OrdinalIgnoreCase));
        if (webUiCheckIndex >= 0)
        {
            string report = webUiCheckIndex + 1 < e.Args.Length ? e.Args[webUiCheckIndex + 1] : "";
            RunWebShellProbeAsync(report);
            return;
        }

        // Vue 壳完整自检：额外初始化 SigXor，验证真实设置与服务状态
        int webUiFullCheckIndex = Array.FindIndex(e.Args, a =>
            string.Equals(a, WebShellProbe.FullArgument, StringComparison.OrdinalIgnoreCase));
        if (webUiFullCheckIndex >= 0)
        {
            string report = webUiFullCheckIndex + 1 < e.Args.Length ? e.Args[webUiFullCheckIndex + 1] : "";
            RunWebShellFullProbeAsync(report);
            return;
        }

        // 右键菜单管理提权子进程：执行完立即退出（绕过单实例）
        var applyIndex = Array.FindIndex(e.Args, a =>
            string.Equals(a, ContextMenuService.ElevatedArgument, StringComparison.OrdinalIgnoreCase));
        if (applyIndex >= 0 && applyIndex + 1 < e.Args.Length)
        {
            ContextMenuService.ExecuteElevatedRequest(e.Args[applyIndex + 1]);
            Shutdown();
            return;
        }

        // 断网修复提权子进程：执行修复步骤、回写结果后退出（绕过单实例）
        var netRepairIndex = Array.FindIndex(e.Args, a =>
            string.Equals(a, NetworkRepairElevation.Argument, StringComparison.OrdinalIgnoreCase));
        if (netRepairIndex >= 0 && netRepairIndex + 1 < e.Args.Length)
        {
            Environment.ExitCode = NetworkRepairElevation.ExecuteElevatedRequest(e.Args[netRepairIndex + 1]);
            Shutdown();
            return;
        }

        // ARP 防护提权子进程：写 / 删静态 ARP 条目后退出（绕过单实例）
        var arpGuardIndex = Array.FindIndex(e.Args, a =>
            string.Equals(a, ArpGuardService.ElevatedArgument, StringComparison.OrdinalIgnoreCase));
        if (arpGuardIndex >= 0 && arpGuardIndex + 1 < e.Args.Length)
        {
            Environment.ExitCode = ArpGuardService.ExecuteElevatedRequest(e.Args[arpGuardIndex + 1]);
            Shutdown();
            return;
        }

        // 管理员编辑 Hosts：绕过单实例，独立小窗。
        // 直接以普通权限运行 --edit-hosts 时先自我提权，保证编辑器启动即具备写权限。
        if (e.Args.Any(a => string.Equals(a, ElevationHelper.EditHostsArgument, StringComparison.OrdinalIgnoreCase)))
        {
            if (!ElevationHelper.IsAdministrator())
            {
                if (!ElevationHelper.TryRunElevated(ElevationHelper.EditHostsArgument))
                {
                    System.Windows.MessageBox.Show(
                        "Hosts 文件编辑器需要管理员权限，已取消提权，编辑器不会打开。",
                        "需要管理员权限",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                }
                Shutdown();
                return;
            }

            var hostsWindow = new HostsEditWindow();
            hostsWindow.Closed += (_, _) => Shutdown();
            CursorScreen.Center(hostsWindow);
            hostsWindow.Show();
            return;
        }

        // 命令行里带文件路径：转给主实例弹预览（文件关联 / 右键「打开方式」都走这里）
        var fileArgs = e.Args
            .Where(a => !a.StartsWith("--", StringComparison.Ordinal))
            .Where(a => !string.IsNullOrWhiteSpace(a))
            .Where(File.Exists)
            .ToArray();

        if (!SingleInstance.TryStartAsPrimary())
        {
            // 二次启动：把文件路径转给主实例后退出
            if (fileArgs.Length > 0)
                SingleInstance.ForwardFilesToPrimary(fileArgs);
            Shutdown();
            return;
        }

        CoreServices.Initialize();
        StartupTrace.Mark("CoreServices.Initialize");
        AutostartHelper.MigrateLegacyNames();
        ThemeManager.ApplyFromSettings();
        WireHostCallbacks();
        StartupTrace.Mark("theme + host callbacks");

        // 默认使用 Vue 单页壳；--legacy-shell / DEVENV_SHELL=legacy 回退旧 WPF 壳。
        // --webui / DEVENV_SHELL=web 仍保留为显式强制开关。
        bool forceWeb = e.Args.Any(a => string.Equals(a, "--webui", StringComparison.OrdinalIgnoreCase))
            || string.Equals(
                Environment.GetEnvironmentVariable("DEVENV_SHELL"),
                "web",
                StringComparison.OrdinalIgnoreCase);
        bool legacyShell = e.Args.Any(a => string.Equals(a, "--legacy-shell", StringComparison.OrdinalIgnoreCase))
            || string.Equals(
                Environment.GetEnvironmentVariable("DEVENV_SHELL"),
                "legacy",
                StringComparison.OrdinalIgnoreCase);
        _webUiMode = forceWeb || !legacyShell;
        if (_webUiMode)
        {
            WebShellHost.Enable();
            StartupTrace.Mark("webui mode");
        }

        // ARP 防护：按设置开启后台监控（只读 ARP 表；写静态条目需要提权）
        CoreServices.ArpGuard.StartIfAutoStart();
        StartupTrace.Mark("ARP guard");

        // 启动时不显示任何窗口，只驻留托盘。主窗口 = 启动器（预热后挂到
        // Application.MainWindow）；热键挂在专用隐藏 HWND 上，功能页一律走工具窗。
        EnsureHotkeyHost();
        StartupTrace.Mark("hotkey host");

        SingleInstance.StartActivateListener(Dispatcher, ShowMainWindow);
        SingleInstance.StartFileListener(Dispatcher, paths => _sigXor?.ShowPreviewForPaths(paths));

        _tray = new TrayIconHost("燧岚开发盒子", LoadAppIcon());
        StartupTrace.Mark("tray icon");
        // 托盘事件在 WinForms 消息循环里触发，统一经 Dispatcher 回 UI 线程
        // 单击托盘 / 「显示主窗口」= 打开启动器（主窗口）
        _tray.MainWindowRequested += () => Dispatcher.InvokeAsync(ShowMainWindow);
        _tray.TranslatorRequested += () => Dispatcher.InvokeAsync(() => ShowTranslatorWindow(new TranslatorRequest { Visible = true }));
        _tray.ClipboardRequested += () => Dispatcher.InvokeAsync(() => ShowClipboardWindow(true));
        _tray.ExitRequested += ExitApp;

        // SigXor 模块：文件快速预览 / 语音输入 / 区域截图 OCR 取色
        _sigXor = new SigXorHost(Dispatcher);
        _sigXor.NotificationRequested += (title, message) =>
            Dispatcher.BeginInvoke(new Action(() => _tray?.ShowBalloon(message, Forms.ToolTipIcon.Info)));
        _sigXor.Initialize();
        StartupTrace.Mark("SigXor.Initialize");

        // 设置对话框的分区内容由 SigXor 模块提供
        SettingsDialogHost.Sections = _sigXor?.CreateSettingsSections();

        _tray.FilePreviewRequested += () => Dispatcher.InvokeAsync(() => ShowFilePreviewDialog());
        _tray.ScreenshotRequested += () => Dispatcher.InvokeAsync(() => _sigXor?.StartCapture());

        // 首次启动就带了文件路径：直接弹预览浮窗
        if (fileArgs.Length > 0)
        {
            Dispatcher.BeginInvoke(new Action(() => _sigXor?.ShowPreviewForPaths(fileArgs)),
                System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }

        _clipboardWatcher = new ClipboardWatcher(_hotkeySource);
        _clipboardWatcher.Captured += OnClipboardCaptured;
        StartupTrace.Mark("clipboard watcher");

        // 启动时带调试路由（DEVENV_START_PAGE）就只打开目标页 / 工具窗，不再额外弹主界面
        var startPage = Environment.GetEnvironmentVariable("DEVENV_START_PAGE");

        // 启动后在后台空闲时把主窗口准备好（屏幕外完成布局与首帧渲染），
        // 之后托盘 / Ctrl+Alt+D 唤起时只是把窗口摆出来，不再临时创建、不会闪。
        // 放到 ApplicationIdle 是为了不拖慢启动本身。预热完成后直接显示主界面。
        Dispatcher.BeginInvoke(
            new Action(() =>
            {
                if (_webUiMode)
                    _ = PrewarmAndOpenWebShellAsync(startPage);
                else
                    _ = PrewarmAndOpenAsync(startPage);
            }),
            System.Windows.Threading.DispatcherPriority.ApplicationIdle);

        // 旧壳调试路由：webui 模式由 PrewarmAndOpenWebShellAsync 自己处理 startPage。
        if (!_webUiMode && !string.IsNullOrWhiteSpace(startPage))
        {
            var pageId = startPage.Trim();
            Dispatcher.BeginInvoke(
                new Action(() => OpenFeatureOrLauncher(pageId)),
                System.Windows.Threading.DispatcherPriority.Background);
        }

        if (!_webUiMode)
            CompleteStartupForUpdate();
        StartupTrace.Mark("startup complete");
    }

    /// <summary>
    /// 启动器预热 / 首次显示。等首次数据装载完成后再预热，菜单在第一帧就是完整的；
    /// 数据失败或超时也照常显示，不能因为后台数据慢而让主界面不出现。
    /// </summary>
    private async Task PrewarmAndOpenAsync(string? startPage)
    {
        StartupTrace.Mark("prewarm begin");
        try
        {
            await ShortcutWindowHost.PrewarmAsync();
        }
        catch (Exception ex)
        {
            StartupTrace.Mark("prewarm failed: " + ex.GetType().Name);
        }

        StartupTrace.Mark("prewarm end");
        try
        {
            if (ShortcutWindowHost.Window is { } launcher)
                MainWindow = launcher;

            if (string.IsNullOrWhiteSpace(startPage))
                ShortcutWindowHost.Open();
            StartupTrace.Mark("launcher open requested");
            StartupTrace.MarkDelayed("stable +2s", TimeSpan.FromSeconds(2));
            StartupTrace.MarkDelayed("stable +6s", TimeSpan.FromSeconds(6));
        }
        catch (Exception ex)
        {
            WriteCrashLog(ex, "PrewarmAndOpen");
        }
    }

    /// <summary>
    /// Vue 主窗口预热 / 首次显示。只有 SPA 完成 app.ready 握手后才写 .update_ok，
    /// 这样坏界面不会让看门狗误判升级成功。
    /// </summary>
    private async Task PrewarmAndOpenWebShellAsync(string? startPage)
    {
        StartupTrace.Mark("webui prewarm begin");
        bool ready = false;
        string? startupFailure = null;
        try
        {
            await WebShellHost.PrewarmAsync();
            ready = true;
            StartupTrace.Mark("webui ready");
        }
        catch (Exception ex)
        {
            startupFailure = ex.Message;
            StartupTrace.Mark("webui prewarm failed: " + ex.GetType().Name);
            WriteCrashLog(ex, "PrewarmAndOpenWebShell");
        }

        try
        {
            if (string.IsNullOrWhiteSpace(startPage))
                WebShellHost.Open();
            else
                WebShellHost.Open(WebShellHost.RouteForStartPage(startPage));

            if (!ready && !string.IsNullOrWhiteSpace(startupFailure))
            {
                WebShellHost.Window?.ShowStartupFailure(
                    "Vue 界面启动失败",
                    $"{startupFailure}\n\n请检查 WebView2 Runtime、日志目录与 crash.log。");
            }

            StartupTrace.Mark("webui open requested");
            StartupTrace.MarkDelayed("stable +2s", TimeSpan.FromSeconds(2));
            StartupTrace.MarkDelayed("stable +6s", TimeSpan.FromSeconds(6));

            // 只有 SPA 真正握手成功才确认更新，坏界面交给看门狗回滚。
            if (ready)
                CompleteStartupForUpdate();
        }
        catch (Exception ex)
        {
            WriteCrashLog(ex, "PrewarmAndOpenWebShell.Open");
        }
    }

    /// <summary>
    /// 更新器重启后的收尾：新版启动成功时写 <c>.update_ok</c> 让看门狗确认，并提示更新/回滚结果。
    /// 普通启动则清掉上次残留的标记。Vue 模式要等 SPA 握手成功后才调用。
    /// </summary>
    private void CompleteStartupForUpdate()
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(UpdateStartupHooks.UpdatedTo))
            {
                File.WriteAllText(UpdatePaths.MarkerPath, DateTime.UtcNow.ToString("O"));
                _tray?.ShowBalloon($"已更新到 v{UpdateStartupHooks.UpdatedTo}", Forms.ToolTipIcon.Info);
                return;
            }

            if (UpdateStartupHooks.ManualRollback)
            {
                _tray?.ShowBalloon("已手动回滚到上一版本", Forms.ToolTipIcon.Info);
                return;
            }

            if (!string.IsNullOrWhiteSpace(UpdateStartupHooks.RolledBackTo))
            {
                _tray?.ShowBalloon(
                    $"更新失败，已回滚到 v{UpdateStartupHooks.RolledBackTo}",
                    Forms.ToolTipIcon.Warning);
                return;
            }

            if (File.Exists(UpdatePaths.MarkerPath))
                File.Delete(UpdatePaths.MarkerPath);
        }
        catch
        {
            // 标记写入失败只影响看门狗判定，不影响正常启动。
        }
    }

    /// <summary>打开设置对话框的指定页签（菜单 / 托盘 / 系统工具入口共用）。</summary>
    private void OpenSigXorSettingsTab(SettingsSection section)
    {
        _sigXor?.OpenSettings(section);
    }

    /// <summary>托盘「文件快速预览…」：选择文件后弹出预览浮窗。</summary>
    private void ShowFilePreviewDialog()
    {
        var dlg = new Forms.OpenFileDialog
        {
            Title = "选择要预览的文件",
            Multiselect = true,
            CheckFileExists = true,
        };
        if (dlg.ShowDialog() != Forms.DialogResult.OK)
            return;
        _sigXor?.ShowPreviewForPaths(dlg.FileNames);
    }

    #region 全局异常

    /// <summary>SigXor 预览链路探针的异步执行入口：跑完写报告文件再退出进程。</summary>
    private async void RunSigXorPreviewProbeAsync(string reportPath)
    {
        int exitCode = 1;
        try
        {
            exitCode = await SigXorPreviewProbe.RunAsync(
                string.IsNullOrWhiteSpace(reportPath) ? [] : [reportPath]);
        }
        catch (Exception ex)
        {
            try { File.WriteAllText(reportPath, $"FATAL {ex}"); } catch { }
        }

        Shutdown(exitCode);
    }

    /// <summary>SigXor 全量自检的异步执行入口：跑完写报告文件再退出进程。</summary>
    private async void RunSigXorDiagnosticsAsync(string reportPath)
    {
        int exitCode = 1;
        try
        {
            exitCode = await SigXorDiagnostics.RunAllAsync(
                string.IsNullOrWhiteSpace(reportPath) ? [] : [reportPath]);
        }
        catch (Exception ex)
        {
            try { File.WriteAllText(reportPath, $"FATAL {ex}"); } catch { }
        }

        Shutdown(exitCode);
    }

    /// <summary>Vue 壳自检：初始化 Core 后跑窗口 / Bridge / 路由 / 主题检查，写完报告退出。</summary>
    private async void RunWebShellProbeAsync(string reportPath)
    {
        int exitCode = 1;
        try
        {
            CoreServices.Initialize();
            ThemeManager.ApplyFromSettings();
            WebShellHost.Enable();
            exitCode = await WebShellProbe.RunAsync(
                string.IsNullOrWhiteSpace(reportPath) ? [] : [reportPath]);
        }
        catch (Exception ex)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(reportPath))
                    File.WriteAllText(reportPath, $"FATAL {ex}");
            }
            catch
            {
                // 报告写不出去时仍以非零退出码结束
            }
        }

        Shutdown(exitCode);
        // WebView2 子进程偶尔会让 Application.Run 返回非预期退出码；探针必须可靠返回结果。
        Environment.Exit(exitCode);
    }

    /// <summary>Vue 壳完整自检：初始化 SigXor 后验证真实设置、服务状态与第二个 WebView2。</summary>
    private async void RunWebShellFullProbeAsync(string reportPath)
    {
        int exitCode = 1;
        SigXorHost? sigXor = null;
        try
        {
            CoreServices.Initialize();
            ThemeManager.ApplyFromSettings();
            WebShellHost.Enable();
            WireHostCallbacks();

            // 自检不加载语音模型，避免几十秒的模型初始化
            Environment.SetEnvironmentVariable("DEVENV_DISABLE_VOICE_AUTOSTART", "1");
            // 允许 SendInput 注入按键，完整自检用它验证快捷键录制
            Environment.SetEnvironmentVariable("DEVENV_ALLOW_INJECTED_HOTKEYS", "1");
            sigXor = new SigXorHost(Dispatcher);
            _sigXor = sigXor;
            sigXor.Initialize(silent: true);

            exitCode = await WebShellProbe.RunAsync(
                string.IsNullOrWhiteSpace(reportPath) ? [] : [reportPath],
                expectSigXor: true);
        }
        catch (Exception ex)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(reportPath))
                    File.WriteAllText(reportPath, $"FATAL {ex}");
            }
            catch
            {
                // 报告写不出去时仍以非零退出码结束
            }
        }
        finally
        {
            try { sigXor?.Dispose(); } catch { /* 退出路径 */ }
            if (ReferenceEquals(_sigXor, sigXor))
                _sigXor = null;
        }

        Shutdown(exitCode);
        Environment.Exit(exitCode);
    }

    /// <summary>未处理异常落盘到 %LOCALAPPDATA%\DevEnv\crash.log：桌面程序崩了用户看不到控制台。</summary>
    private void OnUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
    {
        WriteCrashLog(e.Exception, "Dispatcher");
        e.Handled = true;
    }

    private static void WriteCrashLog(Exception? exception, string source)
    {
        try
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DevEnv");
            Directory.CreateDirectory(dir);
            File.AppendAllText(
                Path.Combine(dir, "crash.log"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{source}]{Environment.NewLine}{exception}{Environment.NewLine}{Environment.NewLine}");
        }
        catch
        {
            // 记录失败就算了
        }
    }

    #endregion

    #region 主窗与托盘

    /// <summary>
    /// 创建仅用于 RegisterHotKey 的消息窗口（HWND_MESSAGE）。
    /// 用 HwndSource 而不是隐藏的 WPF Window：注册热键只需要一个 HWND，
    /// 省掉窗口模板 / 布局 / 合成器初始化，启动更快且不占窗口资源。
    /// </summary>
    private void EnsureHotkeyHost()
    {
        if (_hotkeySource is not null)
            return;

        _hotkeySource = new HwndSource(new HwndSourceParameters("DevEnvHotkeyHost")
        {
            ParentWindow = new IntPtr(-3), // HWND_MESSAGE
            WindowStyle = 0,
            Width = 0,
            Height = 0,
        });
        EnsureHotkeys(_hotkeySource);
    }

    /// <summary>托盘「显示主窗口」/ 单击托盘 / Ctrl+Alt+D / 二次启动：打开产品主窗口。</summary>
    private void ShowMainWindow()
    {
        if (_webUiMode)
        {
            WebShellHost.Open();
            return;
        }

        ShortcutWindowHost.Open();
    }

    /// <summary>
    /// 按 id 打开功能工具窗或启动器页签。
    /// <c>DEVENV_START_PAGE</c> 与 <see cref="HostCallbacks.OnActivateTab"/> 共用。
    /// </summary>
    private void OpenFeatureOrLauncher(string? pageId)
    {
        if (string.IsNullOrWhiteSpace(pageId))
            return;

        var id = pageId.Trim().TrimStart('/');

        // Vue 壳：所有页面 id 都映射到 SPA 路由；未迁移工具由占位页提供“旧窗口打开”回退。
        if (_webUiMode)
        {
            WebShellHost.Open(WebShellHost.RouteForStartPage(id));
            return;
        }

        // 开发环境与熔岩环境已并入主窗口内容区：路由直接显示主窗口并切到对应工作区
        if (string.Equals(id, "devenv", StringComparison.OrdinalIgnoreCase)
            || string.Equals(id, "lava", StringComparison.OrdinalIgnoreCase))
        {
            ShortcutWindowHost.Open(id);
            return;
        }

        if (ViewFactory.IsLauncherPage(id))
        {
            ShortcutWindowHost.Open(id);
            return;
        }

        if (ToolWindowHost.IsTool(id))
        {
            ToolWindowHost.Open(id);
            return;
        }
    }

    /// <summary>关闭遗留 MainWindow → 进托盘而不是退出；返回 true 表示已隐藏。</summary>
    internal bool TryHideToTray(MainWindow window)
    {
        if (_exiting)
            return false;
        window.Hide();
        window.ShowInTaskbar = false;
        if (_tray is not null && !_tray.Visible)
            _tray.Visible = true;
        return true;
    }

    private void ExitApp()
    {
        if (_exiting)
            return;
        _exiting = true;

        // 更新器会等本进程退出后才替换 exe；任何清理步骤出错都不能拦住退出。
        try
        {
            _clipboardWatcher?.Dispose();
            _clipboardWatcher = null;
            try { CoreServices.ArpGuard.Dispose(); } catch { /* 已在退出路径 */ }
            if (_tray is not null)
            {
                _tray.Visible = false;
                _tray.Dispose();
                _tray = null;
            }

            if (_hotkeyHook is not null && _hotkeySource is not null)
                _hotkeySource.RemoveHook(_hotkeyHook);
            _hotkeyHook = null;
            _hotkeys?.Dispose();
            _hotkeys = null;
            try { _hotkeySource?.Dispose(); } catch { /* 已在退出路径 */ }
            _hotkeySource = null;

            ToolWindowHost.CloseAll();
            WebShellHost.Close();
            ShortcutWindowHost.Close();
            AboutHelpDialogHost.Close();
            SettingsDialogHost.Close();
            _translatorWindow?.PrepareForExit();
            _clipboardWindow?.PrepareForExit();
            try { _translatorWindow?.Close(); } catch { /* 已在退出路径 */ }
            try { _clipboardWindow?.Close(); } catch { /* 已在退出路径 */ }
            try { _sigXor?.Dispose(); } catch { /* 已在退出路径 */ }
        }
        catch (Exception ex)
        {
            WriteCrashLog(ex, "ExitApp");
        }
        finally
        {
            try { Shutdown(); } catch { /* 已在退出路径 */ }
            // 个别 COM / 浏览器子进程会让 WPF 清理滞留；更新器和用户都要求进程确实退出。
            Environment.Exit(0);
        }
    }

    private static System.Drawing.Icon? LoadAppIcon()
    {
        var path = BundledResources.GetPath("icon.ico");
        try
        {
            return File.Exists(path) ? new System.Drawing.Icon(path) : null;
        }
        catch
        {
            return null;
        }
    }

    #endregion

    #region 全局热键

    private void EnsureHotkeys(HwndSource source)
    {
        var hwnd = source.Handle;
        if (_hotkeys is null)
        {
            _hotkeys = new GlobalHotkeys(hwnd);
            _hotkeys.ShowWindowPressed += ShowMainWindow;
            _hotkeys.ClipboardPressed += () => ShowClipboardWindow(true);
            _hotkeys.TranslatorPressed += () =>
                ShowTranslatorWindow(new TranslatorRequest { Visible = true, FillClipboard = true });
        }
        else
        {
            _hotkeys.Rebind(hwnd);
        }

        _hotkeyHook ??= (IntPtr _, int msg, IntPtr wParam, IntPtr _, ref bool handled) =>
        {
            if (_hotkeys!.HandleMessage(msg, wParam))
                handled = true;
            return IntPtr.Zero;
        };
        source.AddHook(_hotkeyHook);

        ApplyGlobalHotkeys();
    }

    /// <summary>
    /// 读取 data.json 并注册全局热键。录制快捷键结束后也走这里恢复注册。
    /// </summary>
    private void ApplyGlobalHotkeys(bool notify = true)
    {
        string show = "Ctrl+Alt+D";
        string clipboard = "Ctrl+Space";
        string translator = "Alt+Space";
        try
        {
            var cfg = CoreServices.Settings.GetConfig();
            if (!string.IsNullOrWhiteSpace(cfg.ShowWindowHotkey))
                show = cfg.ShowWindowHotkey;
            if (!string.IsNullOrWhiteSpace(cfg.ClipboardHotkey))
                clipboard = cfg.ClipboardHotkey;
            if (!string.IsNullOrWhiteSpace(cfg.TranslatorHotkey))
                translator = cfg.TranslatorHotkey;
        }
        catch
        {
            // 配置损坏时使用默认值
        }

        if (_hotkeys is not null)
        {
            if (!_hotkeys.ApplyShowWindowHotkey(show) && notify)
                ShowHotkeyFailure(show, "显示主窗口");
            if (!_hotkeys.ApplyClipboardHotkey(clipboard) && notify)
                ShowHotkeyFailure(clipboard, "熔岩剪贴板");
            if (!_hotkeys.ApplyTranslatorHotkey(translator) && notify)
                ShowHotkeyFailure(translator, "熔岩翻译");
        }
    }

    private void ShowHotkeyFailure(string hotkey, string action)
    {
        Dispatcher.BeginInvoke(new Action(() =>
            _tray?.ShowBalloon($"快捷键 {hotkey}（{action}）注册失败，可能已被其它程序占用或格式无效。",
                Forms.ToolTipIcon.Warning)));
    }

    /// <summary>录制快捷键期间挂起全局热键；结束后恢复。</summary>
    private void OnHotkeyCaptureChanged(bool capturing)
    {
        void Apply()
        {
            if (capturing)
            {
                _hotkeys?.Suspend();
                return;
            }

            _hotkeys?.Resume();
            ApplyGlobalHotkeys(notify: false);
        }

        if (Dispatcher.CheckAccess())
            Apply();
        else
            Dispatcher.BeginInvoke(new Action(Apply));
    }

    /// <summary>唤起 / 隐藏翻译窗（WPF 外壳 + WebView2）。</summary>
    internal void ShowTranslatorWindow(TranslatorRequest request)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            _translatorWindow ??= CreateTranslatorWindow();
            if (!request.Visible)
            {
                _translatorWindow.HideAndRelease();
                return;
            }
            AttachOwnerIfMainVisible(_translatorWindow);
            _translatorWindow.ShowAndActivate();
            _translatorWindow.Apply(request);
        }));
    }

    /// <summary>唤起 / 隐藏剪贴板窗（纯 WPF）。</summary>
    internal void ShowClipboardWindow(bool visible)
    {
        if (_webUiMode && visible)
        {
            WebShellHost.Open("/clipboard");
            return;
        }

        Dispatcher.BeginInvoke(new Action(() =>
        {
            _clipboardWindow ??= CreateClipboardWindow();
            if (visible)
            {
                AttachOwnerIfMainVisible(_clipboardWindow);
                _clipboardWindow.ShowAndActivate();
            }
            else
                _clipboardWindow.Hide();
        }));
    }

    private void AttachOwnerIfMainVisible(Window window)
    {
        if (MainWindow is { IsVisible: true } owner && window.Owner is null)
            window.Owner = owner;
    }

    private TranslatorWindow CreateTranslatorWindow()
    {
        var window = new TranslatorWindow();
        // 只有启动器可见时才挂 Owner：owner 隐藏时 owned 窗口也不会显示
        if (MainWindow is { IsVisible: true } owner)
            window.Owner = owner;
        if (Dispatcher.CheckAccess() || _tray is null)
            return window;

        // 环境创建是异步的，共享 Environment 让浏览器进程复用
        _ = Dispatcher.InvokeAsync(async () =>
        {
            var env = await WebView.WebView2EnvironmentFactory.GetSharedAsync();
            window.AttachEnvironment(env);
        });
        return window;
    }

    private ClipboardWindow CreateClipboardWindow()
    {
        var window = new ClipboardWindow();
        if (MainWindow is { IsVisible: true } owner)
            window.Owner = owner;
        return window;
    }

    #endregion

    #region 宿主回调（核心层 → UI 的唯一接缝）

    private void WireHostCallbacks()
    {
        HostCallbacks.OnTrayIconChanged += visible =>
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_tray is not null)
                    _tray.Visible = visible;
            }));
        HostCallbacks.OnGlobalHotkeysChanged += () =>
            Dispatcher.BeginInvoke(new Action(() => ApplyGlobalHotkeys()));
        HotkeyCaptureState.Changed += OnHotkeyCaptureChanged;
        HostCallbacks.OnExitApp += () => Dispatcher.BeginInvoke(ExitApp);
        // 更新时也要走完整的退出路径：先释放托盘 / 钩子 / 窗口，更新器才能拿到 exe 锁。
        HostCallbacks.OnBeforeExitForUpdate += () => Dispatcher.BeginInvoke(ExitApp);
        HostCallbacks.SetClipboardText += text =>
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try { WpfClipboard.SetText(text); } catch { /* 被占用 */ }
            }));
        HostCallbacks.SetClipboardImagePath += path =>
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.UriSource = new Uri(path);
                    bitmap.EndInit();
                    bitmap.Freeze();
                    WpfClipboard.SetImage(bitmap);
                }
                catch
                {
                    // ignore
                }
            }));
        HostCallbacks.RestartElevated += asAdmin => Dispatcher.BeginInvoke(new Action(() => RestartProcess(asAdmin)));
        HostCallbacks.OnArpThreatDetected += item => Dispatcher.BeginInvoke(new Action(() =>
            _tray?.ShowBalloon($"ARP 防护：{item.Message}", Forms.ToolTipIcon.Warning)));
        HostCallbacks.PickExecutable = () =>
        {
            using var dlg = new Forms.OpenFileDialog { Filter = "可执行文件 (*.exe)|*.exe", Multiselect = false };
            return dlg.ShowDialog() == Forms.DialogResult.OK ? dlg.FileName : null;
        };
        HostCallbacks.PickFolder = () =>
        {
            using var dlg = new Forms.FolderBrowserDialog();
            return dlg.ShowDialog() == Forms.DialogResult.OK ? dlg.SelectedPath : null;
        };
        HostCallbacks.PickFiles = filter =>
        {
            using var dlg = new Forms.OpenFileDialog
            {
                Filter = string.IsNullOrWhiteSpace(filter) ? "所有文件|*.*" : filter,
                Multiselect = true,
            };
            return dlg.ShowDialog() == Forms.DialogResult.OK ? dlg.FileNames : null;
        };
        HostCallbacks.SaveFile = (suggested, filter) =>
        {
            using var dlg = new Forms.SaveFileDialog
            {
                FileName = suggested,
                Filter = string.IsNullOrWhiteSpace(filter) ? "所有文件|*.*" : filter,
            };
            return dlg.ShowDialog() == Forms.DialogResult.OK ? dlg.FileName : null;
        };
        HostCallbacks.OnActivateTab += tab => Dispatcher.BeginInvoke(new Action(() =>
        {
            // 系统工具目录里的内置工具（tools/json 等）与功能页（services 等）都开独立窗口
            var tool = tab?.StartsWith("tools/", StringComparison.OrdinalIgnoreCase) == true
                ? tab["tools/".Length..]
                : tab;
            if (!string.IsNullOrWhiteSpace(tool) && ToolWindowHost.IsTool(tool))
            {
                ToolWindowHost.Open(tool);
                return;
            }
            OpenFeatureOrLauncher(tab);
        }));
        HostCallbacks.OnShowTranslator += request => Dispatcher.BeginInvoke(new Action(() => ShowTranslatorWindow(request)));
        HostCallbacks.OnShowClipboard += visible => Dispatcher.BeginInvoke(new Action(() => ShowClipboardWindow(visible)));
        HostCallbacks.OnShowMainWindow += () => Dispatcher.BeginInvoke(new Action(ShowMainWindow));
        // 兼容旧回调：开发环境与熔岩环境已并入主窗口，监控仍打开对应独立工具
        HostCallbacks.OnShowDevelopmentWindow += () =>
            Dispatcher.BeginInvoke(new Action(() => OpenFeatureOrLauncher("devenv")));
        HostCallbacks.OnShowMonitorWindow += () => Dispatcher.BeginInvoke(new Action(() => ToolWindowHost.Open("network")));

        // SigXor 模块接线：核心层与工具目录通过 HostCallbacks 触发模块能力
        HostCallbacks.OnOpenFilePreview += () => Dispatcher.BeginInvoke(new Action(ShowFilePreviewDialog));
        HostCallbacks.OnOpenScreenshot += () => Dispatcher.BeginInvoke(new Action(() => _sigXor?.StartCapture()));
        HostCallbacks.OnOpenSigXorSettings += section => Dispatcher.BeginInvoke(new Action(() => OpenSigXorSettingsTab(section)));
        HostCallbacks.OnOpenSigXorUpdate += () => Dispatcher.BeginInvoke(new Action(() => _sigXor?.OpenUpdateWindow()));
    }

    private static void RestartProcess(bool asAdmin)
    {
        var processPath = Environment.ProcessPath;
        string fileName;
        string arguments;
        // `dotnet run`: ProcessPath is dotnet.exe → relaunch the app assembly under BaseDirectory.
        // Published single-file: ProcessPath is 燧岚开发盒子.exe（Assembly.Location 在单文件下为空）。
        if (processPath is not null
            && Path.GetFileNameWithoutExtension(processPath).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            var dll = Path.Combine(AppContext.BaseDirectory, HostIdentity.AssemblyFileName);
            if (!File.Exists(dll))
                return;
            fileName = processPath;
            arguments = $"\"{dll}\"";
        }
        else
        {
            fileName = processPath ?? string.Empty;
            arguments = string.Empty;
        }

        if (string.IsNullOrEmpty(fileName))
            return;

        try
        {
            if (asAdmin)
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    UseShellExecute = true,
                    Verb = "runas",
                    WorkingDirectory = Environment.CurrentDirectory,
                });
            }
            else
            {
                // explorer 降权重启：去掉管理员令牌
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = string.IsNullOrEmpty(arguments) ? $"\"{fileName}\"" : $"\"{fileName}\" {arguments}",
                    UseShellExecute = true,
                });
            }

            if (System.Windows.Application.Current is App running)
                running.ExitApp();
        }
        catch (Win32Exception)
        {
            // UAC 已取消
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"无法重启: {ex.Message}", "燧岚开发盒子", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    #endregion

    #region 剪贴板历史

    private static void OnClipboardCaptured(ClipboardCapture capture)
    {
        try
        {
            if (capture.Kind == "text")
                _ = CoreServices.Clipboard.CaptureText(capture.Text ?? string.Empty);
            else if (capture.PngBytes is not null)
                _ = CoreServices.Clipboard.CaptureImage(capture.PngBytes);
        }
        catch
        {
            // 写库失败不影响主流程
        }
    }

    #endregion
}