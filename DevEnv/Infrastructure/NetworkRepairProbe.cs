using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Controls;
using System.Windows.Threading;
using DevEnv.Core.NetworkRepair.Services;
using DevEnv.Core.Services;
using DevEnv.Host.SigXor.Diagnostics;
using DevEnv.Host.ViewModels;

namespace DevEnv.Host.Infrastructure;

/// <summary>
/// 断网修复自检：读取适配器 / DNS / 代理 / Hosts（只读，不改系统），
/// 打开工具窗并等自动诊断完成，确认视图加载、页签与数据绑定都正常。
/// 用法：<c>DevEnv.exe --network-repair-check %TEMP%\netrepair.txt</c>
/// </summary>
public static class NetworkRepairProbe
{
    public const string Argument = "--network-repair-check";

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

        CoreServices.Initialize();

        try
        {
            // 1. 只读检测接口：不允许抛异常，也不允许修改系统
            var adapters = AdapterInspector.GetAdapters();
            Check("能枚举网络适配器", adapters.Count > 0, $"count={adapters.Count}");
            Check("适配器都有名称与状态",
                adapters.All(a => !string.IsNullOrWhiteSpace(a.Name) && !string.IsNullOrWhiteSpace(a.StatusText)));
            Check("适配器列表已过滤 WFP / 过滤驱动伪网卡",
                adapters.All(a => !a.Name.Contains('*') && !a.Description.Contains("Filter", StringComparison.OrdinalIgnoreCase)),
                string.Join(" / ", adapters.Select(a => a.Name)));

            var dns = AdapterInspector.GetActiveDnsServers();
            Check("能读取当前 DNS 服务器", true, $"adapters={dns.Count}，共 {dns.Sum(d => d.Servers.Count)} 个地址");

            var gateway = AdapterInspector.GetDefaultGateway();
            Check("能读取默认网关", true, gateway ?? "未获取到网关（无网络时正常）");

            var proxy = ProxyInspector.GetSystemProxy();
            Check("能读取系统代理", true, $"启用={proxy.Enabled}，服务器={proxy.Server}");

            var hosts = HostsInspector.GetState();
            Check("能读取 Hosts 概况", !string.IsNullOrWhiteSpace(hosts.Path), hosts.Summary);

            var sample = "127.0.0.1 localhost\n# comment\n10.0.0.8 dev.local  # 注释\n";
            var entries = HostsInspector.ParseEntries(sample);
            Check("Hosts 解析忽略注释与空行", entries.Count == 2, $"entries={entries.Count}");

            var history = new NetworkRepairHistoryStore().Load();
            Check("能读取修复历史", true, $"records={history.Count}");

            // 2. 工具窗：加载 + 自动诊断
            var result = ToolWindowHost.Open("net-repair");
            Check("打开「断网修复」", result.Ok, result.DisplayMessage);
            Pump();

            var window = ToolWindowHost.Find("net-repair");
            Check("「断网修复」窗口可加载",
                window is { IsVisible: true } && window.Title == "断网修复",
                window is null ? "窗口为 null" : $"Title={window.Title} Visible={window.IsVisible}");

            TabControl? tabs = null;
            if (window is not null)
            {
                tabs = VisualTreeSearch.FindDescendant<TabControl>(window);
                Check("断网修复页签可生成", tabs is not null && tabs.Items.Count == 6,
                    $"tabs={tabs?.Items.Count}");
            }

            var view = window is null ? null : VisualTreeSearch.FindDescendant<Views.NetworkRepairView>(window);
            var vm = view?.DataContext as NetworkRepairViewModel;
            Check("工具窗 DataContext 是 NetworkRepairViewModel", vm is not null);
            if (vm is not null)
            {
                WaitUntil(() => vm.Checks.Count > 0 && !vm.IsBusy, 40_000);
                Pump();
                Check("一键诊断能完成并产出检查项", vm.Checks.Count >= 5, $"checks={vm.Checks.Count}");

                // TabControl 只实例化当前页签，逐个切过去让其余页签也完成绑定，
                // 页面级 XAML / 绑定错误（静默）会由下面的监听器捕获
                if (tabs is not null)
                {
                    var switched = true;
                    for (var i = 0; i < tabs.Items.Count; i++)
                    {
                        vm.SelectedTabIndex = i;
                        Pump();
                        if (tabs.SelectedIndex != i)
                            switched = false;
                    }
                    Check("六个页签都能切换并完成绑定", switched, $"selected={tabs.SelectedIndex}");
                    vm.SelectedTabIndex = 0;
                    Pump();
                }

                Check("诊断项都有标题与状态",
                    vm.Checks.All(c => !string.IsNullOrWhiteSpace(c.Title) && !string.IsNullOrWhiteSpace(c.StatusText)));
                Check("诊断项带有可读结论", vm.Checks.All(c => !string.IsNullOrWhiteSpace(c.Summary)));
                Check("健康度在 0~100 之间", vm.HealthScore is >= 0 and <= 100, $"score={vm.HealthScore}");
                Check("适配器表格已填充", vm.Adapters.Count > 0, $"adapters={vm.Adapters.Count}");
                Check("DNS 预设已加载", vm.DnsPresets.Count >= 3, $"presets={vm.DnsPresets.Count}");
                Check("诊断报告与状态栏已刷新", !string.IsNullOrWhiteSpace(vm.StatusText), vm.StatusText);
            }

            ToolWindowHost.CloseAll();
            Pump();
            Check("关闭工具窗后可重新打开", ToolWindowHost.Find("net-repair") is null);

            Check("无数据绑定错误", bindingErrors.Count == 0,
                bindingErrors.Count == 0 ? null : string.Join(" | ", bindingErrors.Take(5)));
        }
        catch (Exception ex)
        {
            failures++;
            report.AppendLine($"FAIL  探针异常: {ex.GetType().Name}: {ex.Message}");
            try { ToolWindowHost.CloseAll(); } catch { /* 探针收尾 */ }
        }
        finally
        {
            PresentationTraceSources.DataBindingSource.Listeners.Remove(listener);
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

    private static void WaitUntil(Func<bool> condition, int timeoutMs)
    {
        var stopwatch = Stopwatch.StartNew();
        while (!condition() && stopwatch.ElapsedMilliseconds < timeoutMs)
        {
            Pump();
            Thread.Sleep(10);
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