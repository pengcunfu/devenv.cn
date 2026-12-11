using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace DevEnv.Host.SigXor.Diagnostics;

/// <summary>
/// 窗口 / 视图冒烟探针：逐一实例化 SigXor 模块的所有窗口与视图，捕获加载期异常。
/// 用法：燧岚开发盒子.exe --sigxor-smoke [报告路径]
///
/// 用途：页面级 XAML 异常在 WPF 里是静默的（AGENTS.md 第 12 条），
/// 合并进来的 SigXor 有 34 个窗口 / 视图，必须能自动验证。
/// </summary>
public static class SigXorSmokeProbe
{
    public const string Argument = "--sigxor-smoke";

    public static int Run(string[] args)
    {
        var report = new System.Text.StringBuilder();
        int failures = 0;

        void Probe(string name, Action action)
        {
            try
            {
                action();
                report.AppendLine($"OK    {name}");
            }
            catch (Exception ex)
            {
                failures++;
                report.AppendLine($"FAIL  {name}: {ex.GetType().Name}: {ex.Message}");
            }
        }

        var screens = new Services.WpfScreenService();

        // ---- 预览视图（按 PreviewViewModel 的内容类型分发）----
        Probe("Views.FolderView", () => new Views.FolderView());
        Probe("Views.TextView", () => new Views.TextView());
        Probe("Views.HexEditorView", () => new Views.HexEditorView());
        Probe("Views.ImageView", () => new Views.ImageView());
        Probe("Views.InfoView", () => new Views.InfoView());
        Probe("Views.OfficeView", () => new Views.OfficeView());
        Probe("Views.MarkdownView", () => new Views.MarkdownView());
        Probe("Views.HtmlView", () => new Views.HtmlView());
        Probe("Views.AudioView", () => new Views.AudioView());
        Probe("Views.PdfView", () => new Views.PdfView());
        Probe("Views.ArchiveView", () => new Views.ArchiveView());
        Probe("Views.CsvView", () => new Views.CsvView());
        Probe("Views.FontView", () => new Views.FontView());
        Probe("Views.SvgView", () => new Views.SvgView());
        Probe("Views.VideoView", () => new Views.VideoView());

        // ---- WebView2 宿主 ----
        Probe("Views.HtmlWebHost", () => new Views.HtmlWebHost());
        Probe("Views.MarkdownWebHost", () => new Views.MarkdownWebHost());
        Probe("Views.OfficeWebHost", () => new Views.OfficeWebHost());
        Probe("Views.AudioWebHost", () => new Views.AudioWebHost());
        Probe("Views.PdfWebHost", () => new Views.PdfWebHost());
        Probe("Views.SvgWebHost", () => new Views.SvgWebHost());
        Probe("Views.VideoWebHost", () => new Views.VideoWebHost());

        // ---- 窗口 ----
        Probe("Views.ShellPreviewWindow", () => new Views.ShellPreviewWindow());
        // 文件夹预览若缺少 DataTemplate，内容区会退化成 VM 的 ToString（类名），
        // 用户看到的就是「DevEnv.Host.SigXor.ViewModels.FolderContentViewModel」。
        Probe("Views.ShellPreviewWindow.FolderTemplate", () =>
        {
            var window = new Views.ShellPreviewWindow();
            var key = new DataTemplateKey(typeof(ViewModels.FolderContentViewModel));
            if (window.TryFindResource(key) is not DataTemplate)
                throw new InvalidOperationException("FolderContentViewModel 缺少 DataTemplate");
        });
        // 空格预览浮窗：被 Alt+F4 / 任务栏关闭后必须能重建，被最小化后必须能还原，
        // 否则用户会看到「按空格没反应」。
        Probe("Services.ShellPreviewService.ReopenAfterCloseAndMinimize", () =>
        {
            string path = Path.Combine(Path.GetTempPath(), "sigxor-preview-probe.txt");
            File.WriteAllText(path, "sigxor preview probe");

            var settings = new Services.SettingsService();
            using var service = new Services.ShellPreviewService(
                settings,
                new Services.BackupService(settings),
                Dispatcher.CurrentDispatcher,
                new Services.GlobalHotkeyRouter());
            try
            {
                service.ShowPreviewForPaths([path]);

                Views.ShellPreviewWindow? VisibleWindow()
                {
                    return Application.Current?.Windows
                        .OfType<Views.ShellPreviewWindow>()
                        .LastOrDefault(w => w.IsVisible);
                }

                if (VisibleWindow() is not { } first)
                    throw new InvalidOperationException("预览窗未显示");

                // 模拟 Alt+F4 / 任务栏「关闭窗口」：已关闭的 Window 不能再次 Show
                first.Close();
                if (service.IsPreviewVisible)
                    throw new InvalidOperationException("关闭后仍被视为可见");

                service.ShowPreviewForPaths([path]);
                if (!service.IsPreviewVisible || VisibleWindow() is not { } second)
                    throw new InvalidOperationException("关闭后无法重新打开预览");

                // 模拟 Win+D / Win+↓：最小化不应让后续空格失效
                second.WindowState = WindowState.Minimized;
                if (service.IsPreviewVisible)
                    throw new InvalidOperationException("最小化后仍被视为可见");

                service.ShowPreviewForPaths([path]);
                if (!service.IsPreviewVisible || second.WindowState != WindowState.Normal)
                    throw new InvalidOperationException("最小化后无法恢复显示");
            }
            finally
            {
                try { File.Delete(path); } catch { }
            }
        });
        Probe("Views.SigXorGeneralView", () =>
            new Views.SigXorGeneralView(new Services.SettingsService()));
        Probe("Views.SigXorVoiceView", () =>
            new Views.SigXorVoiceView(new Services.SettingsService()));
        Probe("Views.SigXorServiceView", () => new Views.SigXorServiceView());
        Probe("UpdateWindow", () => new UpdateWindow(new ViewModels.UpdateViewModel(new Services.UpdateService())));

        // ---- 宿主设置对话框（平铺五页签）----
        Probe("Windows.SettingsWindow", () =>
        {
            var settings = new Services.SettingsService();
            var window = new Windows.SettingsWindow();
            window.SetGeneralContent(new Views.SigXorGeneralView(settings));
            window.SetHotkeysContent(new DevEnv.Host.Views.HotkeysSettingsView(settings));
            window.SetVoiceContent(new Views.SigXorVoiceView(settings));
            window.SetServiceContent(new Views.SigXorServiceView());
        });
        // ---- 工具窗口 ----
        Probe("Toolkit.Capture.RegionSelectorWindow", () =>
            new Toolkit.Capture.RegionSelectorWindow(null!, default, 1.0));
        Probe("Toolkit.Capture.ScreenshotPreviewWindow", () => new Toolkit.Capture.ScreenshotPreviewWindow());
        Probe("Toolkit.Capture.ScreenshotToolbarWindow", () => new Toolkit.Capture.ScreenshotToolbarWindow(screens));
        Probe("Toolkit.Ocr.OcrResultWindow", () => new Toolkit.Ocr.OcrResultWindow(screens));
        Probe("Toolkit.Voice.VoiceOverlayWindow", () => new Toolkit.Voice.VoiceOverlayWindow(screens));

        string text = report.ToString();
        ProbeOutput.Line(text);
        ProbeOutput.Line($"失败 {failures} 项 / 共 {failures + CountOk(text)} 项");

        if (args.Length > 0 && !string.IsNullOrWhiteSpace(args[0]))
        {
            try { File.WriteAllText(args[0], ProbeOutput.Flush()); } catch { }
        }

        return failures == 0 ? 0 : 1;
    }

    private static int CountOk(string text) =>
        text.Split('\n').Count(l => l.StartsWith("OK ", StringComparison.Ordinal));
}
