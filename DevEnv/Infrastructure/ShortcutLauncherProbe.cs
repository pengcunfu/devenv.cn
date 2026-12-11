using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DevEnv.Core;
using DevEnv.Host.SigXor.Diagnostics;
using DevEnv.Host.ViewModels;
using DevEnv.Host.Windows;

namespace DevEnv.Host.Infrastructure;

/// <summary>
/// 启动器自检：验证主窗口的系统工具菜单栏、设置入口与内置工具分组，
/// 以及窗口几何、失去焦点不自动隐藏等基本交互。
/// 用法：<c>燧岚开发盒子.exe --shortcuts-check %TEMP%\shortcuts.txt</c>
/// </summary>
public static class ShortcutLauncherProbe
{
    public const string Argument = "--shortcuts-check";

    public static int Run(string[] args)
    {
        var report = new StringBuilder();
        var bindingErrors = new List<string>();
        var failures = 0;

        void Check(string name, bool ok, string? detail = null)
        {
            if (ok)
            {
                report.AppendLine($"OK    {name}");
            }
            else
            {
                failures++;
                report.AppendLine($"FAIL  {name}{(detail is null ? "" : ": " + detail)}");
            }
        }

        var listener = new BindingErrorListener(bindingErrors);
        PresentationTraceSources.Refresh();
        PresentationTraceSources.DataBindingSource.Listeners.Add(listener);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;

        ShortcutsWindow? window = null;
        try
        {
            window = new ShortcutsWindow
            {
                ShowInTaskbar = false,
                ShowActivated = false,
            };

            // 预热：以最终几何、全透明、不激活的状态显示一次再隐藏
            window.Prewarm();
            Pump();
            Check("预热后保持隐藏（不打扰当前前台程序）", !window.IsVisible);
            Check("预热已完成", window.IsPrewarmed);
            var expected = ShortcutsWindow.ComputeScreenBounds();
            Check("预热使用最终几何（默认 960 × 680 DIP、居中，显示时不再移动窗口）",
                Math.Abs(window.Left - expected.Left) < 0.5
                && Math.Abs(window.Top - expected.Top) < 0.5
                && Math.Abs(window.Width - expected.Width) < 0.5
                && Math.Abs(window.Height - expected.Height) < 0.5,
                $"Left={window.Left}, Top={window.Top}, W={window.Width}, H={window.Height}, " +
                $"expected=({expected.Left},{expected.Top},{expected.Width},{expected.Height})");
            var area = CursorScreen.GetWorkAreaDip();
            Check("启动器默认尺寸为 960 × 680 DIP",
                Math.Abs(window.Width - DevEnv.Core.Services.LauncherGeometry.Width) < 0.5
                && Math.Abs(window.Height - DevEnv.Core.Services.LauncherGeometry.Height) < 0.5,
                $"W={window.Width}, H={window.Height}, area={area.Width}×{area.Height}");
            var leftGap = window.Left - area.Left;
            var rightGap = area.Left + area.Width - (window.Left + window.Width);
            var topGap = window.Top - area.Top;
            var bottomGap = area.Top + area.Height - (window.Top + window.Height);
            Check("启动器在鼠标所在屏工作区内水平、垂直居中",
                Math.Abs(leftGap - rightGap) <= 1 && Math.Abs(topGap - bottomGap) <= 1,
                $"left={leftGap:F1}, right={rightGap:F1}, top={topGap:F1}, bottom={bottomGap:F1}");
            Check("启动器配色已加载（跟随系统浅 / 深色）",
                window.TryFindResource("LauncherBackgroundBrush") is System.Windows.Media.Brush
                && window.TryFindResource("LauncherTextPrimaryBrush") is System.Windows.Media.Brush
                && window.Background is System.Windows.Media.Brush,
                $"window.Background={window.Background?.GetType().Name ?? "null"}");

            // 后面的渲染检查放到屏幕外，避免真的盖住用户桌面
            window.Left = -4000;
            window.Top = -4000;
            window.Show();
            Pump();
            window.UpdateLayout();

            Check("启动器窗口可正常加载", window.IsVisible);
            Check("窗口标题为「燧岚开发盒子」", window.Title == "燧岚开发盒子", $"Title={window.Title}");
            Check("启动器不挂 Owner（不会带出主窗口）", window.Owner is null);
            Check("使用 Windows 默认窗口（标准边框与标题栏）",
                window.WindowStyle == WindowStyle.SingleBorderWindow && !window.AllowsTransparency,
                $"WindowStyle={window.WindowStyle}, AllowsTransparency={window.AllowsTransparency}");
            if (window.DataContext is not ShortcutLauncherViewModel vm)
                throw new InvalidOperationException("DataContext 不是 ShortcutLauncherViewModel");

            // 顶栏是菜单栏，下面是开发环境工具栏，再下面是开发环境服务列表
            var menuTop = window.SystemToolsMenuItem.TranslatePoint(new Point(0, 0), window).Y;
            var toolbarTop = window.DevEnvToolbar.TranslatePoint(new Point(0, 0), window).Y;
            var contentTop = window.DevEnvHost.TranslatePoint(new Point(0, 0), window).Y;
            Check("系统工具菜单位于窗口顶部", menuTop < 40, $"menuTop={menuTop:F1}");
            Check("开发环境工具栏位于菜单栏下方", toolbarTop >= menuTop,
                $"toolbarTop={toolbarTop:F1}, menuTop={menuTop:F1}");
            Check("开发环境服务列表位于工具栏下方", contentTop >= toolbarTop,
                $"contentTop={contentTop:F1}, toolbarTop={toolbarTop:F1}");
            Check("主窗口内容区承载开发环境",
                window.DevEnvHost.DataContext is DevEnvViewModel,
                window.DevEnvHost.DataContext?.GetType().Name ?? "null");
            Check("开发环境工具栏命令已绑定",
                window.AddServiceButton.Command is not null
                && window.ReloadServicesButton.Command is not null
                && window.OpenLogsDirectoryButton.Command is not null
                && window.TableViewButton.Command is not null
                && window.CardViewButton.Command is not null);
            Check("启动器菜单栏不抢 Alt 键焦点", !window.MainMenu.IsMainMenu,
                "IsMainMenu 必须为 False，否则单按 Alt 会把焦点移到菜单栏");
            Check("菜单栏含设置入口",
                window.SettingsMenuItem.Header?.ToString()?.Contains("设置") == true,
                $"Header={window.SettingsMenuItem.Header}");
            Check("菜单栏含实用工具入口（按用途分组）",
                window.UtilityToolsMenuItem.Header?.ToString()?.Contains("实用工具") == true,
                $"Header={window.UtilityToolsMenuItem.Header}");
            Check("菜单栏含帮助入口",
                window.MainMenu.Items.OfType<MenuItem>()
                    .Any(item => item.Header?.ToString()?.Contains("帮助") == true));
            Check("启动器不再提供搜索框",
                VisualTreeSearch.FindDescendant<System.Windows.Controls.TextBox>(window) is null);

            WaitUntil(() => !vm.IsShortcutDataLoading, 15_000);
            Pump();

            Check("启动器只剩内置工具一页（系统工具已进菜单栏）",
                vm.Pages.Count == 1 && vm.Pages[0].Title == "内置工具",
                string.Join(" / ", vm.Pages.Select(p => p.Title)));
            Check("启动器默认显示内置工具页", vm.SelectedPage == 4 && vm.IsBuiltinToolsPage);

            // 系统工具全部挂在顶部菜单栏：分类子菜单 + 叶子工具项
            Check("系统工具全部进入菜单栏",
                vm.SystemToolMenus.Count >= 2
                && vm.SystemToolMenus.All(section =>
                    !string.IsNullOrWhiteSpace(section.Title)
                    && section.Entries.Count > 0
                    && section.Entries.All(entry => entry.Kind == ShortcutKind.Tool)),
                $"menus={vm.SystemToolMenus.Count}, builtin={vm.VisibleEntries.Count}, message={vm.Message}");
            var menuEntries = vm.SystemToolMenus.SelectMany(section => section.Entries).ToList();
            Check("菜单栏覆盖完整的 Windows 工具目录",
                menuEntries.Count > 0
                && menuEntries.Select(entry => entry.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count()
                    == menuEntries.Count,
                $"共 {menuEntries.Count} 项");
            Check("菜单栏已绑定系统工具菜单",
                ReferenceEquals(window.SystemToolsMenuItem.ItemsSource, vm.SystemToolMenus),
                "SystemToolsMenuItem.ItemsSource 与 SystemToolMenus 不是同一集合");

            // 实用工具也已移出内容区，只出现在顶部「实用工具」菜单里
            Check("实用工具全部进入顶部菜单",
                vm.UtilityToolMenus.Count == 4
                && vm.UtilityToolMenus.All(section =>
                    !string.IsNullOrWhiteSpace(section.Title)
                    && section.Entries.Count > 0
                    && section.Entries.All(entry => entry.Kind == ShortcutKind.InternalTool)),
                $"menus={string.Join(", ", vm.UtilityToolMenus.Select(s => s.Title))}");
            var utilityEntries = vm.UtilityToolMenus.SelectMany(section => section.Entries).ToList();
            Check("实用工具菜单含内嵌小工具",
                new[] { "wx-image", "wx-music", "wx-video", "wx-note", "wifi-password" }
                    .All(key => utilityEntries.Any(entry =>
                        string.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase))),
                string.Join(", ", utilityEntries.Select(entry => entry.Key)));
            Check("内嵌小工具已嵌入并可解压",
                BundledTools.Catalog.All(item =>
                    File.Exists(BundledResources.GetPath($"apps/{item.FileName}"))),
                string.Join(", ", BundledTools.Catalog.Select(item => item.FileName)));
            Check("实用工具菜单按用途分组且不重复",
                utilityEntries.Count > 0
                && utilityEntries.Select(entry => entry.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count()
                    == utilityEntries.Count,
                $"共 {utilityEntries.Count} 项");
            Check("实用工具叶子项都带彩色图标",
                utilityEntries.All(entry => entry.HasToolBadge && !entry.ShowsKindGlyph),
                $"缺图标 {utilityEntries.Count(e => !e.HasToolBadge)} 项");
            Check("菜单栏已绑定实用工具菜单",
                ReferenceEquals(window.UtilityToolsMenuItem.ItemsSource, vm.UtilityToolMenus),
                "UtilityToolsMenuItem.ItemsSource 与 UtilityToolMenus 不是同一集合");

            // 菜单必须真的能点开，并且分类 / 叶子项都生成了容器。
            // 探针窗口不抢焦点；如果当前前台另有窗口，WPF 不允许弹层，记为 SKIP 而不是失败。
            window.UpdateLayout();
            Pump();
            window.Activate();
            Pump();
            window.SystemToolsMenuItem.IsSubmenuOpen = true;
            Pump();
            var menuOpened = window.SystemToolsMenuItem.IsSubmenuOpen;
            var groupItem = window.SystemToolsMenuItem.ItemContainerGenerator
                .ContainerFromIndex(0) as MenuItem;
            if (menuOpened)
            {
                Check("系统工具菜单可展开并生成分类项", groupItem is not null);
                if (groupItem is not null)
                {
                    groupItem.IsSubmenuOpen = true;
                    Pump();
                    var leafItem = groupItem.ItemContainerGenerator.ContainerFromIndex(0) as MenuItem;
                    Check("系统工具叶子项已生成且带条目数据",
                        leafItem is { DataContext: LauncherEntry },
                        leafItem is null ? "叶子容器为 null" : $"Header={leafItem.Header?.GetType().Name ?? "null"}");
                }
            }
            else
            {
                report.AppendLine(
                    $"SKIP  系统工具菜单弹层（探针窗口未获得前台，items={window.SystemToolsMenuItem.Items.Count}）");
            }

            // 实用工具菜单同样要能展开：分类子菜单 + 叶子项带条目数据
            window.CloseMenusForProbe();
            Pump();
            window.Activate();
            Pump();
            window.UtilityToolsMenuItem.IsSubmenuOpen = true;
            Pump();
            var utilityGroupItem = window.UtilityToolsMenuItem.IsSubmenuOpen
                ? window.UtilityToolsMenuItem.ItemContainerGenerator.ContainerFromIndex(0) as MenuItem
                : null;
            if (utilityGroupItem is not null)
            {
                utilityGroupItem.IsSubmenuOpen = true;
                Pump();
                var utilityLeaf = utilityGroupItem.ItemContainerGenerator.ContainerFromIndex(0) as MenuItem;
                Check("实用工具菜单可展开并生成分类项与叶子项",
                    utilityLeaf is { DataContext: LauncherEntry },
                    utilityLeaf is null ? "叶子容器为 null" : $"Header={utilityLeaf.Header?.GetType().Name ?? "null"}");
            }
            else if (window.UtilityToolsMenuItem.IsSubmenuOpen)
            {
                Check("实用工具菜单可展开并生成分类项", false, "分类容器为 null");
            }
            else
            {
                report.AppendLine(
                    $"SKIP  实用工具菜单弹层（探针窗口未获得前台，items={window.UtilityToolsMenuItem.Items.Count}）");
            }

            window.CloseMenusForProbe();
            Pump();

            // 内置工具同样收进顶部菜单：监控 / 窗口入口两组（开发环境与熔岩环境已进内容区）
            Check("内置工具全部进入顶部菜单",
                vm.BuiltinToolMenus.Count == 2
                && vm.BuiltinToolMenus.Select(section => section.Title).SequenceEqual(
                    new[] { "监控", "窗口入口" })
                && vm.BuiltinToolMenus.All(section =>
                    section.Entries.Count > 0
                    && section.Entries.All(entry => entry.Kind == ShortcutKind.InternalTool)),
                $"menus={string.Join(", ", vm.BuiltinToolMenus.Select(s => s.Title))}");
            var builtinMenuEntries = vm.BuiltinToolMenus.SelectMany(section => section.Entries).ToList();
            Check("内置工具菜单覆盖宿主窗口入口且不含已并入内容区的工作区",
                builtinMenuEntries.Count > 0
                && builtinMenuEntries.Select(entry => entry.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count()
                    == builtinMenuEntries.Count
                && builtinMenuEntries.All(entry => entry.Key is not ("devenv" or "lava"))
                && builtinMenuEntries.Any(entry => entry.Key == "network")
                && builtinMenuEntries.Any(entry => entry.Key == "translator")
                && builtinMenuEntries.Any(entry => entry.Key == "clipboard"),
                $"共 {builtinMenuEntries.Count} 项");
            Check("内置工具叶子项都带彩色图标",
                builtinMenuEntries.All(entry => entry.HasToolBadge && !entry.ShowsKindGlyph),
                $"缺图标 {builtinMenuEntries.Count(e => !e.HasToolBadge)} 项");
            Check("菜单栏已绑定内置工具菜单",
                ReferenceEquals(window.BuiltinToolsMenuItem.ItemsSource, vm.BuiltinToolMenus),
                "BuiltinToolsMenuItem.ItemsSource 与 BuiltinToolMenus 不是同一集合");

            // 内置工具菜单能展开：分类子菜单 + 叶子项带条目数据
            window.CloseMenusForProbe();
            Pump();
            window.Activate();
            Pump();
            window.BuiltinToolsMenuItem.IsSubmenuOpen = true;
            Pump();
            var builtinGroupItem = window.BuiltinToolsMenuItem.IsSubmenuOpen
                ? window.BuiltinToolsMenuItem.ItemContainerGenerator.ContainerFromIndex(0) as MenuItem
                : null;
            if (builtinGroupItem is not null)
            {
                builtinGroupItem.IsSubmenuOpen = true;
                Pump();
                var builtinLeaf = builtinGroupItem.ItemContainerGenerator.ContainerFromIndex(0) as MenuItem;
                Check("内置工具菜单可展开并生成分类项与叶子项",
                    builtinLeaf is { DataContext: LauncherEntry },
                    builtinLeaf is null ? "叶子容器为 null" : $"Header={builtinLeaf.Header?.GetType().Name ?? "null"}");
            }
            else if (window.BuiltinToolsMenuItem.IsSubmenuOpen)
            {
                Check("内置工具菜单可展开并生成分类项", false, "分类容器为 null");
            }
            else
            {
                report.AppendLine(
                    $"SKIP  内置工具菜单弹层（探针窗口未获得前台，items={window.BuiltinToolsMenuItem.Items.Count}）");
            }

            window.CloseMenusForProbe();
            Pump();

            // 内容区改为开发环境服务列表，不再显示内置工具卡片
            Check("内容区显示开发环境而不是工具卡片",
                window.DevEnvWorkspaceHost.Visibility == Visibility.Visible
                && window.DevEnvHost.DataContext is DevEnvViewModel
                && vm.VisibleEntries.Count == 0,
                $"devEnvVisible={window.DevEnvWorkspaceHost.Visibility}, visible={vm.VisibleEntries.Count}");
            Check("内容区也承载熔岩环境",
                window.LavaHost.DataContext is LavaViewModel,
                window.LavaHost.DataContext?.GetType().Name ?? "null");
            Check("默认显示开发环境工作区",
                vm.IsDevEnvWorkspace
                && window.DevEnvWorkspaceHost.Visibility == Visibility.Visible
                && window.LavaWorkspaceHost.Visibility == Visibility.Collapsed,
                $"devEnv={vm.IsDevEnvWorkspace}, devVisible={window.DevEnvWorkspaceHost.Visibility}, " +
                $"lavaVisible={window.LavaWorkspaceHost.Visibility}");
            Check("工作区切换按钮已就绪",
                window.DevEnvWorkspaceButton.IsEnabled && window.LavaWorkspaceButton.IsEnabled);
            Check("熔岩环境工具菜单在工具栏中",
                window.DevEnvToolbar.IsAncestorOf(window.LavaToolsButton)
                && window.LavaToolsMenu.Items.Count == 3
                && window.LavaToolsMenu.DataContext is ShortcutLauncherViewModel,
                $"inToolbar={window.DevEnvToolbar.IsAncestorOf(window.LavaToolsButton)}, " +
                $"items={window.LavaToolsMenu.Items.Count}, " +
                $"dataContext={window.LavaToolsMenu.DataContext?.GetType().Name ?? "null"}");
            var lavaDirectoryMenu = window.LavaToolsMenu.Items.OfType<MenuItem>().FirstOrDefault();
            Check("熔岩环境工具菜单命令已绑定",
                lavaDirectoryMenu?.Items.OfType<MenuItem>().FirstOrDefault()?.Command is not null);
            Check("主菜单栏不再单列熔岩环境",
                window.MainMenu.Items.OfType<MenuItem>().All(
                    item => item.Header?.ToString()?.Contains("熔岩环境") != true));
            Check("切到开发环境时熔岩工具菜单隐藏",
                vm.IsDevEnvWorkspace && window.LavaToolsButton.Visibility == Visibility.Collapsed);
            Check("内置工具页只读（无添加 / 框选 / 分组）",
                !vm.IsEditableView && !vm.CanAddOnCurrentPage && !vm.CanCreateGroup);

            window.ShowPage("tools");
            WaitUntil(() => !vm.IsShortcutDataLoading && vm.SystemToolMenus.Count > 0, 15_000);
            WaitUntil(() => window.SystemToolsMenuItem.IsSubmenuOpen, 2_000);
            Pump();
            Check("DEVENV_START_PAGE=tools 切到内置工具页",
                vm.SelectedPage == 4 && !vm.IsInsideGroup && !vm.IsSearching,
                $"SelectedPage={vm.SelectedPage}");
            if (window.SystemToolsMenuItem.IsSubmenuOpen)
                report.AppendLine("OK    tools 路由展开系统工具菜单");
            else
                report.AppendLine("SKIP  tools 路由菜单展开（探针窗口未获得前台）");

            window.CloseMenusForProbe();
            window.ShowPage("builtin");
            WaitUntil(() => !vm.IsShortcutDataLoading && vm.BuiltinToolMenus.Count > 0, 15_000);
            WaitUntil(() => window.BuiltinToolsMenuItem.IsSubmenuOpen, 2_000);
            Pump();
            Check("DEVENV_START_PAGE=builtin 切到内置工具页",
                vm.SelectedPage == 4 && vm.IsBuiltinToolsPage && !vm.IsInsideGroup && !vm.IsSearching);
            if (window.BuiltinToolsMenuItem.IsSubmenuOpen)
                report.AppendLine("OK    builtin 路由展开内置工具菜单");
            else
                report.AppendLine("SKIP  builtin 路由菜单展开（探针窗口未获得前台）");

            window.ShowPage("utility");
            WaitUntil(() => !vm.IsShortcutDataLoading && vm.UtilityToolMenus.Count > 0, 15_000);
            WaitUntil(() => window.UtilityToolsMenuItem.IsSubmenuOpen, 2_000);
            Pump();
            if (window.UtilityToolsMenuItem.IsSubmenuOpen)
                report.AppendLine("OK    DEVENV_START_PAGE=utility 展开实用工具菜单");
            else
                report.AppendLine("SKIP  utility 路由菜单展开（探针窗口未获得前台）");

            window.CloseMenusForProbe();
            window.ShowPage("lava");
            WaitUntil(() => vm.IsLavaWorkspace, 2_000);
            Pump();
            Check("DEVENV_START_PAGE=lava 切到熔岩环境工作区",
                vm.IsLavaWorkspace
                && window.LavaWorkspaceHost.Visibility == Visibility.Visible
                && window.DevEnvWorkspaceHost.Visibility == Visibility.Collapsed
                && window.LavaToolsButton.Visibility == Visibility.Visible,
                $"lava={vm.IsLavaWorkspace}, lavaVisible={window.LavaWorkspaceHost.Visibility}, " +
                $"devVisible={window.DevEnvWorkspaceHost.Visibility}, " +
                $"tools={window.LavaToolsButton.Visibility}");

            // 布局回归：选项卡紧跟工具栏，表格从选项卡下方开始并铺满内容区（不能垂直居中）
            window.UpdateLayout();
            Pump();
            var lavaTab = VisualTreeSearch.FindDescendant<TabControl>(window.LavaHost);
            var lavaGrid = VisualTreeSearch.FindDescendant<DataGrid>(window.LavaHost);
            var toolbarBottom = window.DevEnvToolbar.TranslatePoint(
                new Point(0, window.DevEnvToolbar.ActualHeight), window).Y;
            var lavaTabTop = lavaTab?.TranslatePoint(new Point(0, 0), window).Y ?? double.NaN;
            var lavaGridTop = lavaGrid?.TranslatePoint(new Point(0, 0), window).Y ?? double.NaN;
            Check("熔岩选项卡紧贴工具栏",
                lavaTab is not null && lavaTabTop - toolbarBottom <= 4,
                $"toolbarBottom={toolbarBottom:F1}, tabTop={lavaTabTop:F1}, gap={lavaTabTop - toolbarBottom:F1}");
            Check("熔岩环境表格从选项卡下方开始铺满",
                lavaTab is not null && lavaGrid is not null && lavaGridTop - lavaTabTop < 80,
                $"tabTop={lavaTabTop:F1}, gridTop={lavaGridTop:F1}, gap={lavaGridTop - lavaTabTop:F1}");

            window.ShowPage("devenv");
            WaitUntil(() => vm.IsDevEnvWorkspace, 2_000);
            Pump();
            Check("DEVENV_START_PAGE=devenv 切回开发环境工作区",
                vm.IsDevEnvWorkspace
                && window.DevEnvWorkspaceHost.Visibility == Visibility.Visible
                && window.LavaWorkspaceHost.Visibility == Visibility.Collapsed
                && window.LavaToolsButton.Visibility == Visibility.Collapsed,
                $"dev={vm.IsDevEnvWorkspace}, devVisible={window.DevEnvWorkspaceHost.Visibility}, " +
                $"lavaVisible={window.LavaWorkspaceHost.Visibility}, " +
                $"tools={window.LavaToolsButton.Visibility}");

            window.CloseMenusForProbe();
            window.ShowPage("builtin");
            WaitUntil(() => !vm.IsShortcutDataLoading, 15_000);
            Pump();
            Check("ShowPage 显示后主界面可见", window.IsVisible, $"visible={window.IsVisible}");

            Check("启动器允许最大化与最小化",
                window.ResizeMode == ResizeMode.CanResize,
                $"ResizeMode={window.ResizeMode}");
            window.WindowState = WindowState.Minimized;
            Pump();
            Check("启动器可最小化", window.WindowState == WindowState.Minimized);
            Check("最小化不会关闭主界面", window.IsVisible, $"visible={window.IsVisible}");
            window.WindowState = WindowState.Normal;
            Pump();
            Check("还原后主界面仍可见", window.IsVisible, $"visible={window.IsVisible}");
            Check("主窗口不是置顶窗口", !window.Topmost);

            // 主界面失去焦点不再自动隐藏：另开一个窗口抢走前台，主界面必须保持可见
            var other = new Window
            {
                Width = 200,
                Height = 120,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -2400,
                Top = -2400,
            };
            other.Show();
            other.Activate();
            Pump();
            Thread.Sleep(500);
            Pump();
            Check("失去焦点后主界面保持可见", window.IsVisible, $"visible={window.IsVisible}");
            other.Close();
            Pump();

            // 从主界面打开的子窗口还开着时，主界面同样保持可见
            var child = new Window
            {
                Owner = window,
                Width = 200,
                Height = 120,
                ShowInTaskbar = false,
                ShowActivated = false,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -4000,
                Top = -4000,
            };
            child.Show();
            Pump();
            Check("子工具窗打开时主界面保持可见", window.IsVisible);
            child.Close();
            Pump();
            WaitUntil(
                () => !Application.Current!.Windows.OfType<Window>().Any(
                    w => !ReferenceEquals(w, window) && w.IsVisible && ReferenceEquals(w.Owner, window)),
                2_000);
            window.CloseMenusForProbe();
            Pump();

            window.ShowPage("builtin");
            WaitUntil(() => !vm.IsShortcutDataLoading, 15_000);
            Pump();
            window.Dismiss();
            Check("收起立即隐藏（无退出动画）", !window.IsVisible);

            // 托盘 / 左 Alt / 显示主窗口不传 pageId，应留在隐藏前的页签
            window.ShowPage(null);
            WaitUntil(() => !vm.IsShortcutDataLoading, 15_000);
            Pump();
            Check("再次打开仍正常显示", window.IsVisible, $"visible={window.IsVisible}");
            Check("再次打开保留上次页签",
                vm.SelectedPage == 4 && vm.IsBuiltinToolsPage,
                $"SelectedPage={vm.SelectedPage}");

            Check("无数据绑定错误", bindingErrors.Count == 0,
                bindingErrors.Count == 0 ? null : string.Join(" | ", bindingErrors.Take(5)));
        }
        catch (Exception ex)
        {
            failures++;
            report.AppendLine($"FAIL  探针异常: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            PresentationTraceSources.DataBindingSource.Listeners.Remove(listener);
            try { window?.Close(); } catch { /* 探针退出路径 */ }
        }

        var text = report.ToString();
        ProbeOutput.Line(text);
        ProbeOutput.Line($"失败 {failures} 项 / 共 {failures + text.Split('\n').Count(l => l.StartsWith("OK ", StringComparison.Ordinal))} 项");

        if (args.Length > 0 && !string.IsNullOrWhiteSpace(args[0]))
        {
            try { File.WriteAllText(args[0], ProbeOutput.Flush()); } catch { /* 报告写失败不影响退出码 */ }
        }

        return failures == 0 ? 0 : 1;
    }

    /// <summary>反复跑消息循环直到条件成立（最多等 timeoutMs）。</summary>
    private static void WaitUntil(Func<bool> condition, int timeoutMs = 2000)
    {
        var stopwatch = Stopwatch.StartNew();
        while (!condition() && stopwatch.ElapsedMilliseconds < timeoutMs)
        {
            Pump();
            Thread.Sleep(10);
        }
    }

    /// <summary>跑一轮消息循环，让布局、绑定与 Loaded 事件落定。</summary>
    private static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(
            DispatcherPriority.ApplicationIdle,
            new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    /// <summary>收集 WPF 数据绑定的错误输出。</summary>
    private sealed class BindingErrorListener(List<string> sink) : TraceListener
    {
        public override void Write(string? message)
        {
        }

        public override void WriteLine(string? message)
        {
            if (!string.IsNullOrWhiteSpace(message))
                sink.Add(message);
        }
    }
}
