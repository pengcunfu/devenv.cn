using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using HostViews = DevEnv.Host.Views;

namespace DevEnv.Host.SigXor.Diagnostics;

/// <summary>
/// 设置对话框探针：打开合并后的设置窗口，验证平铺的五页签都能加载并正确切换。
///
/// 用法：燧岚开发盒子.exe --settings-check [报告路径]
///
/// 为什么单独探针：设置窗口的页签内容是运行时注入的（SigXor 模块提供），
/// XAML 本身不报错，只有真正显示出来、切换页签才知道内容是否正常。
/// </summary>
public static class SettingsDialogProbe
{
    public const string Argument = "--settings-check";

    public static int Run(string[] args)
    {
        var report = new System.Text.StringBuilder();
        int failures = 0;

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

        Windows.SettingsWindow? window = null;
        try
        {
            var settings = new Services.SettingsService();
            var generalView = new Views.SigXorGeneralView(settings);
            var hotkeysView = new HostViews.HotkeysSettingsView(settings);
            var voiceView = new Views.SigXorVoiceView(settings);
            var serviceView = new Views.SigXorServiceView();

            window = new Windows.SettingsWindow();
            window.SetGeneralContent(generalView);
            window.SetHotkeysContent(hotkeysView);
            window.SetVoiceContent(voiceView);
            window.SetServiceContent(serviceView);

            // 设置窗口跟随主窗口的尺寸与位置
            var geometryOwner = new Window
            {
                Left = 120,
                Top = 90,
                Width = 910,
                Height = 650,
                WindowStartupLocation = WindowStartupLocation.Manual,
            };
            Check("设置窗口可应用主窗口几何",
                Windows.SettingsDialogHost.ApplyMainWindowBounds(window, geometryOwner));
            Check("设置窗口与主窗口大小位置一致",
                Math.Abs(window.Left - 120) < 0.5
                && Math.Abs(window.Top - 90) < 0.5
                && Math.Abs(window.Width - 910) < 0.5
                && Math.Abs(window.Height - 650) < 0.5,
                $"Left={window.Left}, Top={window.Top}, W={window.Width}, H={window.Height}");

            // 页签数量与标题：平铺四页签，不做二级；关于与帮助已独立成模态框
            var tabs = FindTabControl(window);
            Check("设置窗口包含 TabControl", tabs is not null);
            if (tabs is null)
                throw new InvalidOperationException("未找到 TabControl");

            var headers = tabs.Items.OfType<TabItem>().Select(t => (t.Header as string) ?? "").ToList();
            Check("页签为平铺四层", headers.Count == 4, string.Join(" / ", headers));
            Check("页签含「常规」", headers.Contains("常规"), string.Join(" / ", headers));
            Check("页签含「快捷键」", headers.Contains("快捷键"), string.Join(" / ", headers));
            Check("页签含「语音与截屏」", headers.Contains("语音与截屏"), string.Join(" / ", headers));
            Check("页签含「服务与模型」", headers.Contains("服务与模型"), string.Join(" / ", headers));
            Check("设置窗口不再包含「关于与帮助」页签",
                !headers.Contains("关于与帮助"), string.Join(" / ", headers));

            var hotkeysTab = tabs.Items.OfType<TabItem>()
                .FirstOrDefault(t => (t.Header as string) == "快捷键");
            Check("「快捷键」页内容为 HotkeysSettingsView",
                hotkeysTab?.Content is HostViews.HotkeysSettingsView
                || FindDescendant<HostViews.HotkeysSettingsView>(hotkeysTab) is not null);
            Check("「快捷键」页包含组合键录制控件",
                FindDescendant<DevEnv.Host.Controls.HotkeyRecorderBox>(hotkeysTab) is not null);

            // 常规页里既有主程序设置，也有模块注入的常规选项
            var general = tabs.Items.OfType<TabItem>()
                .FirstOrDefault(t => (t.Header as string) == "常规");
            Check("常规页已加载 SettingsView",
                general?.Content is HostViews.SettingsView
                || FindDescendant<HostViews.SettingsView>(general) is not null);
            Check("常规页已注入模块常规选项",
                general is not null && FindDescendant<Views.SigXorGeneralView>(general) is not null);

            // 切到「语音与截屏」页，内容能渲染
            var voice = tabs.Items.OfType<TabItem>()
                .FirstOrDefault(t => (t.Header as string) == "语音与截屏");
            tabs.SelectedItem = voice;
            Check("切到「语音与截屏」页签", tabs.SelectedItem == voice);
            Check("该页签内容为 SigXorVoiceView",
                FindDescendant<Views.SigXorVoiceView>(voice) is not null);

            // 切到「服务与模型」页，内容能渲染
            var service = tabs.Items.OfType<TabItem>()
                .FirstOrDefault(t => (t.Header as string) == "服务与模型");
            tabs.SelectedItem = service;
            Check("切到「服务与模型」页签", tabs.SelectedItem == service);
            Check("该页签内容为 SigXorServiceView",
                FindDescendant<Views.SigXorServiceView>(service) is not null);

            // 「关于与帮助」已独立成模态窗口
            Windows.AboutHelpWindow? aboutWindow = null;
            try
            {
                aboutWindow = new Windows.AboutHelpWindow
                {
                    ShowInTaskbar = false,
                    ShowActivated = false,
                    WindowStartupLocation = WindowStartupLocation.Manual,
                    Left = -4000,
                    Top = -4000,
                };
                aboutWindow.Show();
                aboutWindow.UpdateLayout();
                var aboutView = FindDescendant<HostViews.AboutHelpView>(aboutWindow);
                Check("独立关于窗口可显示", aboutWindow.IsVisible && aboutView is not null);
                Check("独立关于窗口包含检查更新按钮",
                    aboutView is not null && FindDescendant<Button>(aboutView) is not null);
            }
            finally
            {
                aboutWindow?.Close();
            }

            // 显示一遍，触发 Loaded / 布局，捕获静默的 XAML 异常
            window.Show();
            window.UpdateLayout();
            Check("设置窗口可正常显示", window.IsVisible);

            // 四个页签依次切换一遍
            foreach (var header in new[] { "常规", "快捷键", "语音与截屏", "服务与模型" })
            {
                var tab = tabs.Items.OfType<TabItem>().FirstOrDefault(t => (t.Header as string) == header);
                tabs.SelectedItem = tab;
                window.UpdateLayout();
                Check($"页签「{header}」可正常切换", tabs.SelectedItem == tab);
            }
        }
        catch (Exception ex)
        {
            failures++;
            report.AppendLine($"FAIL  探针异常: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            try { window?.Close(); } catch { }
        }

        string text = report.ToString();
        ProbeOutput.Line(text);
        ProbeOutput.Line($"失败 {failures} 项 / 共 {failures + CountOk(text)} 项");

        if (args.Length > 0 && !string.IsNullOrWhiteSpace(args[0]))
        {
            try { File.WriteAllText(args[0], ProbeOutput.Flush()); } catch { }
        }

        return failures == 0 ? 0 : 1;
    }

    private static TabControl? FindTabControl(DependencyObject root)
    {
        if (root is TabControl tab) return tab;
        foreach (var child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is DependencyObject obj && FindTabControl(obj) is { } found)
                return found;
        }
        return null;
    }

    /// <summary>在视觉树里找某个类型的子元素（用于确认内容确实挂上了）。</summary>
    private static T? FindDescendant<T>(DependencyObject? root) where T : DependencyObject
    {
        if (root is null) return null;
        if (root is T typed) return typed;
        foreach (var child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is DependencyObject obj && FindDescendant<T>(obj) is { } found)
                return found;
        }
        return null;
    }

    private static int CountOk(string text) =>
        text.Split('\n').Count(l => l.StartsWith("OK ", StringComparison.Ordinal));
}
