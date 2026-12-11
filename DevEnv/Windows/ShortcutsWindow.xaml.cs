using System.Runtime.InteropServices;
using System.Windows;
using Microsoft.Win32;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using DevEnv.Host.Infrastructure;
using DevEnv.Host.ViewModels;

namespace DevEnv.Host.Windows;

/// <summary>
/// 启动器（主窗口）：顶部菜单栏承载全部工具、熔岩环境菜单与设置，
/// 菜单栏下方的工作区工具栏在开发环境与熔岩环境之间切换。
/// 本地应用 / 文件夹 / 网站 / 开始菜单的快捷方式界面已移除。
/// 非模态、单实例（由 <see cref="ShortcutWindowHost"/> 管理），托盘 / 热键唤起。
/// </summary>
public partial class ShortcutsWindow : Window
{
    /// <summary>浅色 / 深色两套启动器配色，与开始菜单保持一致。</summary>
    private static readonly Uri LauncherLightPalette =
        new("/Themes/Launcher.Light.xaml", UriKind.Relative);

    private static readonly Uri LauncherDarkPalette =
        new("/Themes/Launcher.Dark.xaml", UriKind.Relative);

    /// <summary>是否已经预热过：预热后视觉树已构建，首次打开不再临时创建。</summary>
    public bool IsPrewarmed { get; private set; }

    /// <summary>启动器可见期间监听 Win 键：用户要打开开始菜单时先把窗口收起。</summary>
    private readonly WinKeyDismissHook _winKeyHook;

    /// <summary>DEVENV_START_PAGE=tools：数据落定后自动展开「系统工具」菜单。</summary>
    private bool _openSystemToolsMenuPending;

    /// <summary>DEVENV_START_PAGE=builtin：数据落定后自动展开「内置工具」菜单。</summary>
    private bool _openBuiltinToolsMenuPending;

    /// <summary>DEVENV_START_PAGE=utility：数据落定后自动展开「实用工具」菜单。</summary>
    private bool _openUtilityToolsMenuPending;

    public ShortcutsWindow()
    {
        InitializeComponent();
        ApplySystemColorScheme();

        // ContextMenu 不属于可视树，不会自动继承窗口的 DataContext，这里手动补上。
        LavaToolsMenu.DataContext = ViewModel;

        ViewModel.SystemToolMenus.CollectionChanged += (_, _) => TryOpenSystemToolsMenu();
        ViewModel.BuiltinToolMenus.CollectionChanged += (_, _) => TryOpenBuiltinToolsMenu();
        ViewModel.UtilityToolMenus.CollectionChanged += (_, _) => TryOpenUtilityToolsMenu();

        _winKeyHook = new WinKeyDismissHook(Dispatcher);
        _winKeyHook.WindowsKeyPressed += OnWindowsKeyPressed;

        Closed += (_, _) => _winKeyHook.Dispose();
    }

    private ShortcutLauncherViewModel ViewModel => (ShortcutLauncherViewModel)DataContext;

    /// <summary>首次数据装载任务；启动预热在显示窗口前等它完成，避免先闪一帧空菜单。</summary>
    public Task FirstLoadCompleted => ViewModel.FirstLoadCompleted;

    /// <summary>
    /// 把窗口在内存里准备好：在最终位置以完全透明、不抢焦点的状态显示一次再隐藏，
    /// 让 WPF 完成 HWND 创建、模板加载、布局与首帧渲染，首次打开不会先闪空白。
    /// </summary>
    public void Prewarm()
    {
        if (IsPrewarmed || IsVisible)
            return;

        IsPrewarmed = true;
        var showActivated = ShowActivated;
        try
        {
            ShowActivated = false;
            ApplyScreenBounds();
            Opacity = 0;

            Show();
            UpdateLayout();
            Dispatcher.Invoke(new Action(() => { }), DispatcherPriority.Render);
        }
        catch
        {
            // 预热失败不影响正常打开（只是首帧慢一点），忽略即可
        }
        finally
        {
            Hide();
            Opacity = 1;
            ShowActivated = showActivated;
            // 预热只是一次性布局，不保留开发环境 / 熔岩环境的后台轮询
            ViewModel.DevEnv.StopPolling();
            ViewModel.Lava.StopPolling();
        }
    }

    /// <summary>默认 960 × 680 DIP，在工作区内水平、垂直居中；只在几何确实不同时才改。</summary>
    private void ApplyScreenBounds()
    {
        var bounds = ComputeScreenBounds();

        if (WindowState != WindowState.Normal)
            WindowState = WindowState.Normal;

        if (double.IsNaN(Left) || Math.Abs(Left - bounds.Left) > 0.5)
            Left = bounds.Left;
        if (double.IsNaN(Top) || Math.Abs(Top - bounds.Top) > 0.5)
            Top = bounds.Top;
        if (double.IsNaN(Width) || Math.Abs(Width - bounds.Width) > 0.5)
            Width = bounds.Width;
        if (double.IsNaN(Height) || Math.Abs(Height - bounds.Height) > 0.5)
            Height = bounds.Height;
    }

    /// <summary>启动器的目标屏幕区域（DIP）；自检探针用同一份计算做断言。</summary>
    internal static Rect ComputeScreenBounds() => CursorScreen.GetLauncherBoundsDip();

    /// <summary>启动器配色跟随 Windows 的开始菜单：读取系统「应用模式」。</summary>
    private void ApplySystemColorScheme()
    {
        var target = SystemUsesLightAppTheme() ? LauncherLightPalette : LauncherDarkPalette;
        var merged = Resources.MergedDictionaries;
        for (var i = 0; i < merged.Count; i++)
        {
            if (!IsLauncherPalette(merged[i]))
                continue;

            if (!string.Equals(
                    merged[i].Source?.OriginalString,
                    target.OriginalString,
                    StringComparison.OrdinalIgnoreCase))
            {
                merged[i] = new ResourceDictionary { Source = target };
            }
            return;
        }

        merged.Insert(0, new ResourceDictionary { Source = target });
    }

    private static bool IsLauncherPalette(ResourceDictionary dictionary)
    {
        var source = dictionary.Source?.OriginalString;
        return source is not null
            && (source.EndsWith("Launcher.Light.xaml", StringComparison.OrdinalIgnoreCase)
                || source.EndsWith("Launcher.Dark.xaml", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>系统「应用模式」是否为浅色；读不到时按浅色处理。</summary>
    private static bool SystemUsesLightAppTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var value = key?.GetValue("AppsUseLightTheme");
            return value is null || Convert.ToInt32(value) != 0;
        }
        catch
        {
            return true;
        }
    }

    /// <summary>
    /// 显示启动器并切到 tools / builtin 页签；<c>pageId</c> 为空则保留上次页签。
    /// apps / folders / webs / startmenu 已在 <see cref="ShortcutWindowHost"/> 里转到独立窗口。
    /// </summary>
    public void ShowPage(string? pageId)
    {
        ApplySystemColorScheme();

        ViewModel.Message = string.Empty;
        ViewModel.Notice = string.Empty;
        ViewModel.ReloadIfStale(TimeSpan.FromSeconds(1));
        StartupTrace.Mark("launcher reload checked");
        if (!string.IsNullOrWhiteSpace(pageId))
            ViewModel.SelectedPage = NormalizePageId(pageId);

        // 内容区已无工具卡片，tools / builtin / utility 路由统一改为展开对应的顶部菜单；
        // lava / devenv 路由切换内容区的工作区，其余路由（含无 pageId）保留上次工作区。
        var route = pageId?.Trim().TrimStart('/');
        if (string.Equals(route, "lava", StringComparison.OrdinalIgnoreCase))
            ViewModel.IsLavaWorkspace = true;
        else if (string.Equals(route, "devenv", StringComparison.OrdinalIgnoreCase))
            ViewModel.IsLavaWorkspace = false;

        _openSystemToolsMenuPending = string.Equals(route, "tools", StringComparison.OrdinalIgnoreCase);
        _openBuiltinToolsMenuPending = string.Equals(route, "builtin", StringComparison.OrdinalIgnoreCase);
        _openUtilityToolsMenuPending = string.Equals(route, "utility", StringComparison.OrdinalIgnoreCase);

        if (!IsVisible)
        {
            if (!IsPrewarmed)
                Prewarm();

            ApplyScreenBounds();
            Show();
        }

        // 窗口真正显示后才开始轮询当前工作区（Prewarm 结束时会把轮询停掉）
        UpdateWorkspacePolling();
        StartupTrace.Mark("launcher visible");

        _winKeyHook.Install();

        BringToForeground();
        TryOpenSystemToolsMenu();
        TryOpenBuiltinToolsMenu();
        TryOpenUtilityToolsMenu();
    }

    /// <summary>数据落定且窗口可见后展开系统工具菜单；WPF 弹出菜单挂在窗口上，隐藏时打不开。</summary>
    private bool TryOpenSystemToolsMenu()
    {
        if (!_openSystemToolsMenuPending || ViewModel.SystemToolMenus.Count == 0 || !IsVisible)
            return false;

        _openSystemToolsMenuPending = false;
        SystemToolsMenuItem.IsSubmenuOpen = true;
        return true;
    }

    /// <summary>数据落定且窗口可见后展开内置工具菜单。</summary>
    private bool TryOpenBuiltinToolsMenu()
    {
        if (!_openBuiltinToolsMenuPending || ViewModel.BuiltinToolMenus.Count == 0 || !IsVisible)
            return false;

        _openBuiltinToolsMenuPending = false;
        BuiltinToolsMenuItem.IsSubmenuOpen = true;
        return true;
    }

    /// <summary>数据落定且窗口可见后展开实用工具菜单。</summary>
    private bool TryOpenUtilityToolsMenu()
    {
        if (!_openUtilityToolsMenuPending || ViewModel.UtilityToolMenus.Count == 0 || !IsVisible)
            return false;

        _openUtilityToolsMenuPending = false;
        UtilityToolsMenuItem.IsSubmenuOpen = true;
        return true;
    }

    /// <summary>把窗口拉到前台，但只做一次，避免反复激活导致闪烁。</summary>
    private void BringToForeground()
    {
        Activate();
        if (GetForegroundWindow() == new WindowInteropHelper(this).Handle)
            return;
        SigXor.Services.WindowPlacement.ForceForeground(this);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    /// <summary>启动器内容区为开发环境 / 熔岩环境工作区；tools / builtin / utility 路由由 <see cref="ShowPage"/> 展开对应菜单。</summary>
    private static int NormalizePageId(string? pageId) => 4;

    /// <summary>从外部收起（Win 键按下、Esc、自检探针等）。</summary>
    public void Dismiss() => HideLauncher();

    private void HideLauncher()
    {
        if (!IsVisible)
            return;

        Hide();
        ViewModel.DevEnv.StopPolling();
        ViewModel.Lava.StopPolling();
        _winKeyHook.Uninstall();
    }

    /// <summary>自检探针用：关闭可能残留的菜单，避免影响后续交互检查。</summary>
    internal void CloseMenusForProbe()
    {
        SystemToolsMenuItem.IsSubmenuOpen = false;
        BuiltinToolsMenuItem.IsSubmenuOpen = false;
        UtilityToolsMenuItem.IsSubmenuOpen = false;
        LavaToolsMenu.IsOpen = false;
        if (Root.ContextMenu is { IsOpen: true } menu)
            menu.IsOpen = false;
    }

    private void OnWindowsKeyPressed()
    {
        if (!IsVisible || WindowState == WindowState.Minimized)
            return;

        HideLauncher();
    }

    #region 交互

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                e.Handled = true;
                HideLauncher();
                break;

            case Key.F5:
                e.Handled = true;
                ViewModel.Reload(forceStartMenuRefresh: true);
                ViewModel.DevEnv.Reload();
                ViewModel.Lava.Refresh();
                break;

            case Key.Enter:
                if (Keyboard.FocusedElement is FrameworkElement { DataContext: LauncherEntry focused })
                {
                    e.Handled = true;
                    ViewModel.Launch(focused);
                }
                else if (Keyboard.FocusedElement is not ButtonBase && ViewModel.VisibleEntries.Count > 0)
                {
                    e.Handled = true;
                    ViewModel.Launch(ViewModel.VisibleEntries[0]);
                }
                break;
        }
    }

    /// <summary>系统工具菜单项单击：运行对应工具，主界面保持打开。</summary>
    private void OnSystemToolMenuClick(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { DataContext: LauncherEntry entry })
            return;

        ViewModel.Message = string.Empty;
        ViewModel.Launch(entry);
    }

    /// <summary>工具栏「开发环境」：内容区切回开发环境。</summary>
    private void OnDevEnvWorkspaceClick(object sender, RoutedEventArgs e) => SwitchWorkspace(lava: false);

    /// <summary>工具栏「熔岩环境」：内容区切换到熔岩环境。</summary>
    private void OnLavaWorkspaceClick(object sender, RoutedEventArgs e) => SwitchWorkspace(lava: true);

    /// <summary>工具栏「工具」：在按钮下方展开熔岩环境的目录 / 工具 / 帮助菜单。</summary>
    private void OnLavaToolsMenuClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.ContextMenu is not { } menu)
            return;

        menu.PlacementTarget = button;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void SwitchWorkspace(bool lava)
    {
        if (ViewModel.IsLavaWorkspace == lava)
            return;

        ViewModel.Message = string.Empty;
        ViewModel.Notice = string.Empty;
        ViewModel.IsLavaWorkspace = lava;
        UpdateWorkspacePolling();
    }

    /// <summary>只让当前工作区轮询；窗口不可见时两个工作区都停止，避免驻留托盘时后台扫进程。</summary>
    private void UpdateWorkspacePolling()
    {
        if (!IsVisible)
        {
            ViewModel.DevEnv.StopPolling();
            ViewModel.Lava.StopPolling();
            return;
        }

        if (ViewModel.IsLavaWorkspace)
        {
            ViewModel.DevEnv.StopPolling();
            ViewModel.Lava.StartPolling();
        }
        else
        {
            ViewModel.Lava.StopPolling();
            ViewModel.DevEnv.StartPolling();
        }
    }

    /// <summary>菜单栏「设置」：打开合并后的设置对话框。</summary>
    private void OnSettingsMenuClick(object sender, RoutedEventArgs e) => SettingsDialogHost.Open();

    /// <summary>菜单栏「帮助 → 关于与帮助」：打开独立的关于模态框。</summary>
    private void OnAboutMenuClick(object sender, RoutedEventArgs e) => AboutHelpDialogHost.Open();

    #endregion

    #region 右键菜单

    private void OnReloadMenu(object sender, RoutedEventArgs e)
    {
        ViewModel.Reload(forceStartMenuRefresh: true);
        ViewModel.DevEnv.Reload();
        ViewModel.Lava.Refresh();
    }

    private void OnCloseMenu(object sender, RoutedEventArgs e) => HideLauncher();

    #endregion
}
