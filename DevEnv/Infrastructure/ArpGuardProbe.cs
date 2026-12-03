using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Windows.Controls;
using System.Windows.Threading;
using DevEnv.Core.Services;
using DevEnv.Host.SigXor.Diagnostics;
using DevEnv.Host.ViewModels;
using DevEnv.Host.Views;
using DevEnv.Host.Windows;

namespace DevEnv.Host.Infrastructure;

/// <summary>
/// ARP 防护自检：验证工具窗能加载、ARP 表能读取、两个页签能切换，
/// 以及视图没有数据绑定错误（WPF 的 XAML / 绑定异常是静默的）。
/// 用法：<c>燧岚开发盒子.exe --arp-guard-check %TEMP%\arpguard.txt</c>
/// </summary>
public static class ArpGuardProbe
{
    public const string Argument = "--arp-guard-check";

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

        try
        {
            CoreServices.Initialize();

            var result = ToolWindowHost.Open("arp-guard");
            Check("打开「ARP 防护」工具窗", result.Ok, result.DisplayMessage);
            Pump();

            var window = ToolWindowHost.Find("arp-guard");
            Check("「ARP 防护」窗口可加载",
                window is { IsVisible: true } && window.Title == "ARP 防护",
                window is null ? "窗口为 null" : $"Title={window.Title} Visible={window.IsVisible}");

            var view = window?.Host.Content as ArpGuardView;
            Check("工具窗内容为 ARP 防护视图", view is not null);
            if (view is null)
                return Finish();

            var vm = view.DataContext as ArpGuardViewModel;
            Check("视图模型已绑定", vm is not null);
            if (vm is null)
                return Finish();

            Pump();
            Check("已读取 ARP 表快照", !string.IsNullOrWhiteSpace(vm.Summary), vm.Summary);
            Check("已展示网关或网络状态", !string.IsNullOrWhiteSpace(vm.GatewaySummary), vm.GatewaySummary);
            Check("监控开关命令可用", vm.ToggleMonitoringCommand.CanExecute(null));
            Check("扫描局域网命令可用", vm.ScanLanCommand.CanExecute(null));

            var snapshot = CoreServices.ArpGuard.GetSnapshot();
            var devices = snapshot.Devices ?? [];
            Check("服务返回适配器列表", snapshot.Adapters is not null);
            Check("ARP 设备行列表可渲染", snapshot.Devices is not null);
            Check("ARP 表地址与 MAC 解析正确",
                devices.All(d =>
                    IPAddress.TryParse(d.IpAddress, out _)
                    && !string.IsNullOrWhiteSpace(d.MacAddress)
                    && d.MacAddress.Split('-').Length == 6),
                string.Join(" | ", devices.Take(3).Select(d => $"{d.IpAddress} {d.MacAddress}")));
            Check("绑定列表与事件记录可读取",
                snapshot.Bindings is not null && snapshot.Events is not null);

            var tabs = VisualTreeSearch.FindDescendant<TabControl>(view);
            Check("找到「ARP 表 / 事件记录」页签", tabs is { Items.Count: 2 });
            if (tabs is not null)
            {
                tabs.SelectedIndex = 1;
                Pump();
                Check("事件记录页可切换", tabs.SelectedIndex == 1);
                tabs.SelectedIndex = 0;
                Pump();
                Check("ARP 表页可切换", tabs.SelectedIndex == 0);
            }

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
            try { ToolWindowHost.CloseAll(); } catch { /* 探针收尾 */ }
        }

        return Finish();

        int Finish()
        {
            PresentationTraceSources.DataBindingSource.Listeners.Remove(listener);

            var text = report.ToString();
            ProbeOutput.Line(text);
            ProbeOutput.Line(
                $"失败 {failures} 项 / 共 {failures + text.Split('\n').Count(l => l.StartsWith("OK ", StringComparison.Ordinal))} 项");

            if (args.Length > 0 && !string.IsNullOrWhiteSpace(args[0]))
            {
                try { File.WriteAllText(args[0], ProbeOutput.Flush()); } catch { /* 报告写失败不影响退出码 */ }
            }

            return failures == 0 ? 0 : 1;
        }
    }

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(
            DispatcherPriority.ApplicationIdle,
            new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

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
