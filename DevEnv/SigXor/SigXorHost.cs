using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using DevEnv.Core;
using DevEnv.Core.SigXor;
using DevEnv.Core.SigXor.Toolkit;
using DevEnv.Host.SigXor.Services;
using DevEnv.Host.SigXor.Toolkit.Capture;
using DevEnv.Host.SigXor.Toolkit.Voice;
using DevEnv.Host.SigXor.ViewModels;
using DevEnv.Host.SigXor.Views;
using DevEnv.Host.Views;
using HostWindows = DevEnv.Host.Windows;

namespace DevEnv.Host.SigXor;

/// <summary>
/// SigXor 模块装配入口。
///
/// 原 SigXor 独立应用的 <c>App</c> 已改造为此类：
/// - 不再继承 <see cref="Application"/>、不再自带托盘 / 单实例 / 独立入口
///   （这些统一由 <c>DevEnv.Host.App</c> 与 <c>TrayIconHost</c> 提供）；
/// - 只保留模块自己的接线与生命周期，把窗口与服务的创建交给宿主调用。
///
/// 生命周期：宿主在 <c>App.OnStartup</c> 调 <see cref="Initialize"/>，
/// 在退出时调 <see cref="Dispose"/>。
/// </summary>
public sealed class SigXorHost : IDisposable
{
    private readonly SettingsService _settings = new();
    private readonly BackupService _backup;
    private readonly Dispatcher _dispatcher;

    private GlobalHotkeyRouter? _hotkeyRouter;
    private GlobalHotkeyService? _hotkeys;
    private DispatcherTimer? _hotkeyWatchdog;
    private WpfScreenService? _screens;
    private ShellPreviewService? _shellPreview;
    private VoiceInputService? _voiceService;
    private ScreenshotService? _screenshotService;

    private SigXorGeneralView? _generalView;
    private HotkeysSettingsView? _hotkeysView;
    private SigXorVoiceView? _voiceView;
    private SigXorServiceView? _serviceView;
    private ISettingsSections? _sections;
    private UpdateWindow? _updateWindow;
    private bool _disposed;

    public SigXorHost(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _backup = new BackupService(_settings);
    }

    /// <summary>模块已初始化完成（热键钩子、后台服务就位）。</summary>
    public bool IsInitialized { get; private set; }

    /// <summary>语音服务是否正在运行。</summary>
    public bool IsVoiceServiceRunning => _voiceService?.IsRunning == true;

    /// <summary>语音服务是否正在处理一次识别。</summary>
    public bool IsVoiceServiceProcessing => _voiceService?.IsProcessing == true;

    /// <summary>语音服务当前状态文案。</summary>
    public string VoiceStatusMessage => _voiceService?.Status.Message
        ?? (IsVoiceServiceRunning ? "运行中" : "未运行");

    /// <summary>当前快捷键说明（供「服务与模型」页展示）。</summary>
    public string CurrentShortcutHint
    {
        get
        {
            var settings = _settings.Current;
            return $"语音：{ShortcutDefinition.FormatVoiceShortcut(settings.Voice.Shortcut)}；"
                 + $"截屏：{ShortcutDefinition.FormatCaptureModifier(settings.Capture.Modifier, settings.Voice.Shortcut, settings.Capture.AllowBareBacktick)}；"
                 + $"文件预览：{ShortcutDefinition.FormatPreviewShortcut(settings.Preview.OpenShortcut)}；"
                 + $"关闭预览：{ShortcutDefinition.FormatPreviewShortcut(settings.Preview.CloseShortcut)}。";
        }
    }

    /// <summary>WebUI bridge 读取设置：返回与 settings.json 同结构的深拷贝。</summary>
    public AppSettings GetSettingsSnapshot() =>
        JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(_settings.Current)) ?? new AppSettings();

    /// <summary>
    /// WebUI bridge 保存设置。只覆盖设置页管理的字段，未知字段保持原值；
    /// 数值范围校验失败时抛 <see cref="ArgumentOutOfRangeException"/>，由 bridge 转成错误响应。
    /// </summary>
    public void ApplySettings(AppSettings incoming)
    {
        if (incoming is null)
            throw new ArgumentNullException(nameof(incoming));

        incoming.Voice ??= new VoiceSettings();
        incoming.Capture ??= new CaptureSettings();
        incoming.Preview ??= new PreviewSettings();
        incoming.Ui ??= new UiSettings();

        RequireRange(incoming.TextFontSize, 8, 72, "文本字号");
        RequireRange(incoming.HexFontSize, 8, 32, "十六进制字号");
        if (incoming.BytesPerRow < 8 || incoming.BytesPerRow > 32)
            throw new ArgumentOutOfRangeException(nameof(incoming.BytesPerRow), "每行字节数需在 8–32 之间。");
        RequireRange(incoming.Voice.HoldThresholdSeconds, 0.1, 5, "长按阈值");
        RequireRange(incoming.Voice.TypingDelay, 0, 2, "输入延迟");

        var settings = _settings.Current;

        settings.BackupEnabled = incoming.BackupEnabled;
        settings.CheckUpdatesOnStartup = incoming.CheckUpdatesOnStartup;
        settings.TextFontFamily = string.IsNullOrWhiteSpace(incoming.TextFontFamily)
            ? "Consolas"
            : incoming.TextFontFamily.Trim();
        settings.TextFontSize = incoming.TextFontSize;
        settings.HexFontSize = incoming.HexFontSize;
        settings.BytesPerRow = incoming.BytesPerRow;

        settings.Voice.Shortcut = ShortcutDefinition.NormalizeVoiceShortcut(incoming.Voice.Shortcut);
        settings.Voice.HoldThresholdSeconds = incoming.Voice.HoldThresholdSeconds;
        settings.Voice.Engine = string.IsNullOrWhiteSpace(incoming.Voice.Engine) ? "sensevoice" : incoming.Voice.Engine;
        settings.Voice.Language = string.IsNullOrWhiteSpace(incoming.Voice.Language) ? "auto" : incoming.Voice.Language;
        settings.Voice.UseClipboard = incoming.Voice.UseClipboard;
        settings.Voice.TypingDelay = incoming.Voice.TypingDelay;
        settings.Voice.AutoStartService = incoming.Voice.AutoStartService;
        settings.Voice.DebugMode = incoming.Voice.DebugMode;
        settings.Voice.SaveAudioFiles = incoming.Voice.SaveAudioFiles;

        settings.Capture.Enabled = incoming.Capture.Enabled;
        settings.Capture.Modifier = ShortcutDefinition.NormalizeCaptureModifier(incoming.Capture.Modifier);
        settings.Capture.AllowBareBacktick = incoming.Capture.AllowBareBacktick;

        settings.Preview.OpenShortcut = ShortcutDefinition.NormalizePreviewShortcut(
            incoming.Preview.OpenShortcut, ShortcutDefinition.PreviewSpace);
        settings.Preview.CloseShortcut = ShortcutDefinition.NormalizePreviewShortcut(
            incoming.Preview.CloseShortcut, ShortcutDefinition.PreviewEscape);

        settings.Ui.ShowNotifications = incoming.Ui.ShowNotifications;

        _settings.Save();
        Services.PreviewTextZoom.Reset();
        RefreshShortcutHint();
        _hotkeys?.Reinstall();
    }

    private static void RequireRange(double value, double min, double max, string name)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value < min || value > max)
            throw new ArgumentOutOfRangeException(name, $"{name}需在 {min}–{max} 之间。");
    }

    /// <summary>保存快捷键后重新挂一次低级钩子，确保新的单键绑定立即生效。</summary>
    public void ReinstallHotkeyHook() => _hotkeys?.Reinstall();

    /// <summary>模块产生的通知（气泡提示），由宿主转发到托盘。</summary>
    public event Action<string, string>? NotificationRequested;

    /// <summary>语音服务状态变化，由宿主转发到托盘菜单。</summary>
    public event Action<VoiceServiceStatus>? VoiceStatusChanged;

    /// <summary>
    /// 初始化模块：迁移旧配置、注册语法高亮、装配热键路由与三个后台服务。
    /// </summary>
    /// <param name="silent">静默启动（开机自启时不弹气泡、不检查更新）。</param>
    public void Initialize(bool silent = false)
    {
        if (IsInitialized) return;

        AppPaths.EnsureCreated();
        if (SigXorSettingsMigrator.TryMigrate(_settings.Current))
            _settings.Save();

        // 注册自定义语法高亮定义（JSON、TOML、YAML、Log）
        SyntaxHighlightingService.Initialize();

        // 全局键盘钩子：资源管理器里按空格预览。
        // 钩子必须先于各服务创建，三个服务都注册到同一个路由上：
        //   截图 300 > 语音 200 > 预览 100（优先级高的先拿到按键）
        _hotkeyRouter = new GlobalHotkeyRouter();
        _hotkeys = new GlobalHotkeyService
        {
            KeyDown = _hotkeyRouter.HandleKeyDown,
            KeyUp = _hotkeyRouter.HandleKeyUp,
        };
        _screens = new WpfScreenService();

        _shellPreview = new ShellPreviewService(_settings, _backup, _dispatcher, _hotkeyRouter);
        _voiceService = new VoiceInputService(_settings, _hotkeyRouter, _screens, _dispatcher);
        _voiceService.NotificationRequested += (title, message) => NotificationRequested?.Invoke(title, message);
        _voiceService.StatusChanged += (_, status) => VoiceStatusChanged?.Invoke(status);

        _screenshotService = new ScreenshotService(_settings, _hotkeyRouter, _screens, _dispatcher);
        _screenshotService.NotificationRequested += (title, message) => NotificationRequested?.Invoke(title, message);

        _hotkeys.Install();
        StartHotkeyWatchdog();

        // 后台预热 WebView2 环境与各预览宿主，缩短 md / pdf / office 首次预览等待
        WebViewHostPool.StartWarmup(_dispatcher);

        if (_settings.Current.Voice.AutoStartService
            && !string.Equals(
                Environment.GetEnvironmentVariable("DEVENV_DISABLE_VOICE_AUTOSTART"),
                "1",
                StringComparison.Ordinal))
            _ = _voiceService.TryAutoStartAsync();

        if (!silent)
            CheckForUpdatesOnStartup();

        IsInitialized = true;
    }

    /// <summary>
    /// 低级键盘钩子看门狗。Windows 在钩子回调超过 LowLevelHooksTimeout 后会静默卸载
    /// WH_KEYBOARD_LL，且没有 API 能查询状态；UI 线程被 WebView2 初始化、大图片 /
    /// Office 预览阻塞时就会触发，表现为空格预览、截图、语音偶发全部失灵。定时重挂一次
    /// 代价可以忽略，大约 15 秒内自动恢复。
    /// </summary>
    private void StartHotkeyWatchdog()
    {
        _hotkeyWatchdog = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromSeconds(15),
        };
        _hotkeyWatchdog.Tick += (_, _) => _hotkeys?.Reinstall();
        _hotkeyWatchdog.Start();
    }

    /// <summary>打开预览浮窗预览给定文件（多文件时可用 ↑/↓ 切换）。</summary>
    public void ShowPreviewForPaths(IEnumerable<string> paths, bool forceLegacy = false)
    {
        if (!IsInitialized) Initialize();
        _shellPreview?.ShowPreviewForPaths(paths, forceLegacy);
    }

    /// <summary>开始区域截图（拖动选区 → 工具条 → OCR / 取色 / 保存）。</summary>
    public void StartCapture() => _screenshotService?.StartCapture();

    /// <summary>启动语音服务。</summary>
    public void StartVoiceService() => _ = _voiceService?.StartServiceAsync();

    /// <summary>停止语音服务。</summary>
    public void StopVoiceService() => _voiceService?.StopService();

    /// <summary>
    /// 打开设置：内容已并入燧岚开发盒子的设置对话框，这里只负责跳转到对应页签。
    /// </summary>
    /// <param name="section">目标页签（常规 / 快捷键 / 语音与截屏 / 服务与模型）。</param>
    public void OpenSettings(SettingsSection section = SettingsSection.General)
    {
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.Invoke(() => OpenSettings(section));
            return;
        }

        // 先确保分区内容已就绪，宿主取内容时才有东西可注入
        EnsureSettingsSections();

        int index = section switch
        {
            SettingsSection.Hotkeys => HostWindows.SettingsDialogHost.HotkeysTabIndex,
            SettingsSection.Voice => HostWindows.SettingsDialogHost.VoiceTabIndex,
            SettingsSection.Service => HostWindows.SettingsDialogHost.ServiceTabIndex,
            _ => HostWindows.SettingsDialogHost.GeneralTabIndex,
        };
        HostWindows.SettingsDialogHost.Open(index);
    }

    /// <summary>创建设置对话框需要的四个分区内容（供宿主注入）。</summary>
    public ISettingsSections CreateSettingsSections()
    {
        if (!_dispatcher.CheckAccess())
            return _dispatcher.Invoke(CreateSettingsSections);

        EnsureSettingsSections();
        return _sections!;
    }

    /// <summary>构建（并缓存）四个分区视图。</summary>
    private void EnsureSettingsSections()
    {
        if (_sections is not null) return;

        _generalView ??= new SigXorGeneralView(_settings);
        _hotkeysView ??= new HotkeysSettingsView(_settings, OnShortcutsSaved);
        _voiceView ??= new SigXorVoiceView(_settings);
        _serviceView ??= new SigXorServiceView(_voiceService);

        RefreshShortcutHint();

        _sections = new SettingsSections(_generalView, _hotkeysView, _voiceView, _serviceView);
    }

    /// <summary>「快捷键」页保存后，刷新「服务与模型」页里的使用说明。</summary>
    private void OnShortcutsSaved() => RefreshShortcutHint();

    private void RefreshShortcutHint()
    {
        _serviceView?.SetShortcutHint(_hotkeysView?.ShortcutHint ?? _voiceView?.ShortcutHint);
    }

    /// <summary>打开更新窗口（单实例复用，关闭后重建）。</summary>
    public void OpenUpdateWindow()
    {
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.Invoke(OpenUpdateWindow);
            return;
        }

        if (_updateWindow is not null)
        {
            try
            {
                _updateWindow.Show();
                _updateWindow.Activate();
                _updateWindow.WindowState = WindowState.Normal;
                return;
            }
            catch (ArgumentException)
            {
                try { _updateWindow.Close(); } catch { }
                _updateWindow = null;
            }
        }

        var updater = new UpdateService();
        _updateWindow = new UpdateWindow(new UpdateViewModel(updater));
        _updateWindow.Closed += (_, _) => _updateWindow = null;
        Host.Infrastructure.CursorScreen.Center(_updateWindow);
        _updateWindow.Show();
        _updateWindow.Activate();
    }

    /// <summary>启动时后台静默检查更新（受设置开关控制）；发现新版本用气泡轻提示。</summary>
    private async void CheckForUpdatesOnStartup()
    {
        try
        {
            if (!_settings.Current.CheckUpdatesOnStartup) return;

            var updater = new UpdateService();
            if (!updater.IsUpdateCapable) return; // 调试构建 / 非安装态：跳过

            bool hasUpdate = await updater.CheckForUpdatesAsync();
            if (!hasUpdate) return; // 已是最新

            NotificationRequested?.Invoke("燧岚开发盒子有可用更新",
                $"新版本 v{updater.PendingVersion} 已发布（当前 v{updater.CurrentVersion}），点击此提示可查看。");
        }
        catch
        {
            // 离线 / GitHub 限流 / 网络异常：静默失败，不打扰用户
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        try { _generalView = null; _voiceView = null; _serviceView = null; _sections = null; } catch { }
        try { _updateWindow?.Close(); } catch { }
        try { _hotkeyWatchdog?.Stop(); _hotkeyWatchdog = null; } catch { }
        try { _voiceService?.Dispose(); } catch { }
        try { _screenshotService?.Dispose(); } catch { }
        try { _shellPreview?.Dispose(); } catch { }
        try { WebViewHostPool.DisposeAll(); } catch { }
        try { _hotkeys?.Dispose(); } catch { }
    }
}
