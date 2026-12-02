using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevEnv.Core.NetworkRepair.Models;
using DevEnv.Core.NetworkRepair.Services;
using DevEnv.Core.Services;
using DevEnv.Host.Infrastructure;
using DevEnv.Host.Windows;

namespace DevEnv.Host.ViewModels;

/// <summary>
/// 断网修复：一键诊断 + 常见断网故障修复（Winsock / TCP-IP、DNS、代理、Hosts、网卡）。
/// 修复动作需要管理员权限时自动拉起 runas 子进程，执行完把结果回写到本页。
/// </summary>
public sealed partial class NetworkRepairViewModel : ObservableObject, IDisposable
{
    private const string ToolId = "net-repair";

    private readonly NetworkRepairService _service = CoreServices.NetworkRepair;
    private CancellationTokenSource? _cts;
    private bool _autoLoadStarted;
    private bool _disposed;

    public NetworkRepairViewModel()
    {
        IsElevated = _service.IsElevated;
        foreach (var (name, primary, secondary) in AdapterInspector.RecommendedDnsServers)
        {
            DnsPresets.Add(new DnsPresetItem
            {
                Name = name,
                Primary = primary,
                Secondary = secondary,
            });
        }
        SelectedPreset = DnsPresets.FirstOrDefault();
        RefreshAll();
    }

    public ObservableCollection<DiagnosticCheckItem> Checks { get; } = [];
    public ObservableCollection<AdapterRowItem> Adapters { get; } = [];
    public ObservableCollection<DnsServerRowItem> DnsServers { get; } = [];
    public ObservableCollection<DnsPresetItem> DnsPresets { get; } = [];
    public ObservableCollection<RepairHistoryItem> History { get; } = [];

    [ObservableProperty]
    private bool _isElevated;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DiagnoseCommand), nameof(FixCommand), nameof(OneKeyRepairCommand),
        nameof(ResetStackCommand), nameof(ApplyDnsPresetCommand), nameof(RestoreAutoDnsCommand),
        nameof(EnableAdapterCommand), nameof(DisableAdapterCommand), nameof(RestartAdapterCommand),
        nameof(ClearProxyCommand), nameof(CleanHostsCommand), nameof(TestConnectivityCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string _statusText = "准备就绪";

    [ObservableProperty]
    private string _message = string.Empty;

    [ObservableProperty]
    private bool _hasError;

    [ObservableProperty]
    private string _overviewText = "尚未诊断";

    [ObservableProperty]
    private string _overviewHint = "点击「一键诊断」检查网卡、网关、DNS、代理与 Hosts";

    [ObservableProperty]
    private string _overviewStateKey = "Unknown";

    [ObservableProperty]
    private int _healthScore;

    [ObservableProperty]
    private bool _hasDiagnosed;

    [ObservableProperty]
    private string _proxySummary = "读取中…";

    [ObservableProperty]
    private string _proxyDetail = string.Empty;

    [ObservableProperty]
    private string _proxyStateKey = "Unknown";

    [ObservableProperty]
    private string _hostsSummary = "读取中…";

    [ObservableProperty]
    private string _hostsDetail = string.Empty;

    [ObservableProperty]
    private string _hostsStateKey = "Unknown";

    [ObservableProperty]
    private string _hostsPath = string.Empty;

    [ObservableProperty]
    private string _lastBackupPath = string.Empty;

    [ObservableProperty]
    private AdapterRowItem? _selectedAdapter;

    [ObservableProperty]
    private DnsPresetItem? _selectedPreset;

    [ObservableProperty]
    private string _connectivityTarget = "www.baidu.com";

    [ObservableProperty]
    private string _connectivityResult = string.Empty;

    [ObservableProperty]
    private string _connectivityStateKey = "Unknown";

    [ObservableProperty]
    private string _outputText = string.Empty;

    [ObservableProperty]
    private int _selectedTabIndex;

    public string ElevationText => IsElevated
        ? "当前以管理员身份运行"
        : "当前为普通权限，需要管理员的修复会自动弹出 UAC";

    /// <summary>视图首次显示时自动诊断一次。</summary>
    public void AutoDiagnose()
    {
        if (_autoLoadStarted)
            return;
        _autoLoadStarted = true;
        if (DiagnoseCommand.CanExecute(null))
            DiagnoseCommand.Execute(null);
    }

    #region 刷新与诊断

    [RelayCommand]
    private void RefreshAll()
    {
        if (_disposed)
            return;

        var adapters = _service.GetAdapters();
        var selectedName = SelectedAdapter?.Name;
        Adapters.Clear();
        foreach (var adapter in adapters)
            Adapters.Add(new AdapterRowItem(adapter));
        SelectedAdapter = Adapters.FirstOrDefault(a => a.Name == selectedName && a.Enabled)
            ?? Adapters.FirstOrDefault(a => a.Enabled);

        DnsServers.Clear();
        foreach (var server in _service.GetDnsServers())
            DnsServers.Add(new DnsServerRowItem(server));

        RefreshProxy();
        RefreshHosts();
        RefreshHistory();
        IsElevated = _service.IsElevated;
        OnPropertyChanged(nameof(ElevationText));
    }

    private void RefreshProxy()
    {
        var proxy = _service.GetProxy();
        if (proxy.Enabled)
        {
            ProxyStateKey = "Warning";
            ProxySummary = $"已开启系统代理：{proxy.Server}";
            ProxyDetail = string.IsNullOrWhiteSpace(proxy.AutoConfigUrl)
                ? "代理软件退出后如果这里仍然开启，浏览器会表现为「打不开网页」。"
                : $"PAC 脚本：{proxy.AutoConfigUrl}";
        }
        else if (proxy.HasResidue)
        {
            ProxyStateKey = "Warning";
            ProxySummary = "代理已关闭，但残留了代理地址";
            ProxyDetail = $"残留地址：{proxy.Server}";
        }
        else if (!string.IsNullOrWhiteSpace(proxy.AutoConfigUrl))
        {
            ProxyStateKey = "Info";
            ProxySummary = "使用 PAC 自动配置脚本";
            ProxyDetail = proxy.AutoConfigUrl;
        }
        else
        {
            ProxyStateKey = proxy.AutoDetect ? "Info" : "Ok";
            ProxySummary = proxy.AutoDetect ? "未使用代理（开启自动检测）" : "未使用系统代理";
            ProxyDetail = "系统代理关闭时，浏览器直接连接互联网。";
        }
    }

    private void RefreshHosts()
    {
        var hosts = _service.GetHosts();
        HostsPath = hosts.Path;
        LastBackupPath = hosts.LastBackupPath;
        HostsSummary = hosts.Summary;
        HostsDetail = hosts.SuspiciousCount > 0
            ? "敏感域名被改写为内网 / 回环地址，可能造成部分网站无法访问。"
            : hosts.EntryCount > 0
                ? "如果这些条目不是你添加的，建议清理；清理前会自动备份。"
                : "Hosts 只包含注释与本机域名，解析全部走 DNS。";
        HostsStateKey = hosts.SuspiciousCount > 0
            ? "Warning"
            : hosts.EntryCount > 0 ? "Warning" : "Ok";
    }

    private void RefreshHistory()
    {
        History.Clear();
        foreach (var entry in _service.GetHistory())
            History.Add(new RepairHistoryItem(entry));
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task DiagnoseAsync()
    {
        var cts = new CancellationTokenSource();
        _cts = cts;
        IsBusy = true;
        HasError = false;
        Message = string.Empty;
        StatusText = "正在诊断…";

        try
        {
            var progress = new Progress<string>(text => StatusText = text);
            var report = await _service.DiagnoseAsync(progress, cts.Token).ConfigureAwait(true);

            Checks.Clear();
            foreach (var check in report.Checks)
                Checks.Add(new DiagnosticCheckItem(check));

            HasDiagnosed = true;
            HealthScore = report.HealthScore;
            OverviewStateKey = report.OverviewStatus.ToString();
            OverviewText = report.OverviewText;
            OverviewHint = report.OverviewStatus == CheckStatus.Ok
                ? $"诊断完成（{report.Checks.Count} 项全部正常）"
                : $"共 {report.Checks.Count} 项检查，发现 {report.ProblemCount} 项需要关注；可单项修复或直接一键修复";
            StatusText = $"诊断完成，健康度 {report.HealthScore} / 100";
            HostServices.SetPageStatus(OverviewText, ToolId);
        }
        catch (OperationCanceledException)
        {
            StatusText = "诊断已取消";
        }
        catch (Exception ex)
        {
            HasError = true;
            StatusText = "诊断失败";
            Message = $"诊断失败：{ex.Message}";
        }
        finally
        {
            if (ReferenceEquals(_cts, cts))
                _cts = null;
            cts.Dispose();
            IsBusy = false;
        }
    }

    private bool CanRun() => !IsBusy;

    #endregion

    #region 修复

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task FixAsync(string? fixId)
    {
        if (string.IsNullOrWhiteSpace(fixId))
            return;

        var (title, confirm) = FixMeta(fixId);
        if (!Confirm(confirm, title))
            return;

        // 诊断页的「切换公共 DNS」面向全部启用中的网卡；DNS 页签的按钮才会只作用于选中网卡
        var adapter = fixId switch
        {
            RepairFixIds.SetPublicDns => null,
            RepairFixIds.EnableAdapter => Adapters.FirstOrDefault(a => !a.Enabled)?.Name
                ?? SelectedAdapter?.Name,
            _ => SelectedAdapter?.Enabled == true ? SelectedAdapter.Name : null,
        };
        var preset = SelectedPreset ?? DnsPresets.FirstOrDefault();

        await ExecuteFixAsync(
            fixId,
            title,
            () => _service.ApplyFixAsync(
                fixId,
                adapter,
                fixId == RepairFixIds.SetPublicDns ? preset?.Primary : null,
                fixId == RepairFixIds.SetPublicDns ? preset?.Secondary : null,
                _cts?.Token ?? CancellationToken.None)).ConfigureAwait(true);
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task OneKeyRepairAsync()
    {
        var (title, confirm) = FixMeta(RepairFixIds.FullRepair);
        if (!Confirm(confirm, title))
            return;

        await ExecuteFixAsync(
            RepairFixIds.FullRepair,
            title,
            () => _service.ApplyFixAsync(RepairFixIds.FullRepair, token: _cts?.Token ?? CancellationToken.None),
            autoDiagnose: true).ConfigureAwait(true);
    }

    /// <summary>协议修复页的组合按钮：只重置 Winsock，或同时重置 TCP/IP。</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task ResetStackAsync(string? includeTcpIp)
    {
        var withTcpIp = string.Equals(includeTcpIp, "full", StringComparison.OrdinalIgnoreCase);
        var title = withTcpIp ? "重置网络协议" : "重置 Winsock";
        var confirm = withTcpIp
            ? "将重置 Winsock 目录与 TCP/IP 协议栈，完成后需要重启电脑。是否继续？"
            : "将重建 Winsock 目录，完成后需要重启电脑才能完全生效。是否继续？";
        if (!Confirm(confirm, title))
            return;

        await ExecuteFixAsync(
            withTcpIp ? RepairFixIds.ResetStackFull : RepairFixIds.ResetStackWinsock,
            title,
            () => _service.ApplyFixAsync(
                withTcpIp ? RepairFixIds.ResetStackFull : RepairFixIds.ResetStackWinsock,
                token: _cts?.Token ?? CancellationToken.None)).ConfigureAwait(true);
    }

    private async Task ExecuteFixAsync(
        string key,
        string title,
        Func<Task<RepairOutcome>> action,
        bool autoDiagnose = false)
    {
        var cts = new CancellationTokenSource();
        _cts = cts;
        IsBusy = true;
        HasError = false;
        StatusText = $"正在执行：{title}…";

        RepairOutcome? outcome = null;
        try
        {
            outcome = await action().ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            StatusText = "操作已取消";
            Message = "操作已取消";
        }
        catch (Exception ex)
        {
            HasError = true;
            StatusText = "修复失败";
            Message = $"修复失败：{ex.Message}";
        }
        finally
        {
            if (ReferenceEquals(_cts, cts))
                _cts = null;
            cts.Dispose();
            IsBusy = false;
        }

        if (outcome is null)
            return;

        AppendOutput(outcome);
        Message = outcome.RequiresRestart
            ? outcome.Summary + "（需要重启电脑后生效）"
            : outcome.Summary;
        HasError = !outcome.Succeeded;
        StatusText = outcome.Succeeded ? $"{title}：完成" : $"{title}：失败";
        HostServices.SetPageStatus(Message, ToolId);

        RefreshAll();
        await Task.Yield();

        if (autoDiagnose)
        {
            if (DiagnoseCommand.CanExecute(null))
                await DiagnoseAsync().ConfigureAwait(true);
        }
        else if (HasDiagnosed)
        {
            OverviewHint = "修复已执行，建议点「一键诊断」复查当前状态";
        }
    }

    private void AppendOutput(RepairOutcome outcome)
    {
        var builder = new StringBuilder();
        builder.Append('[').Append(DateTime.Now.ToString("HH:mm:ss")).Append("] ")
            .Append(outcome.Title).Append("：")
            .Append(outcome.Succeeded ? "成功" : "失败")
            .Append(" · ").AppendLine(outcome.Summary);
        foreach (var action in outcome.Actions)
        {
            builder.Append("  · ").Append(action.Succeeded ? "✓ " : "✗ ")
                .Append(action.Title).Append("：").AppendLine(action.Detail);
        }
        builder.AppendLine();

        OutputText = OutputText.Length == 0
            ? builder.ToString()
            : builder + OutputText;
    }

    private static bool Confirm(string? message, string title) =>
        string.IsNullOrWhiteSpace(message)
        || ConfirmDialog.Show(HostServices.DialogOwner, message, title);

    /// <summary>每个修复动作的标题与需要确认的文案；无需确认的返回 null。</summary>
    private static (string Title, string? Confirm) FixMeta(string fixId) => fixId switch
    {
        RepairFixIds.ResetWinsock => ("重置 Winsock", "将重建 Winsock 目录，完成后需要重启电脑才能完全生效。是否继续？"),
        RepairFixIds.ResetTcpIp => ("重置 TCP/IP", "将重置 IPv4 / IPv6 协议栈，完成后建议重启电脑。是否继续？"),
        RepairFixIds.RenewDhcp => ("刷新地址租约", "将释放并重新获取 IP 地址，网络会短暂中断。是否继续？"),
        RepairFixIds.FullRepair => ("一键修复",
            "将依次执行：启用被禁用的网卡、恢复 DHCP、刷新 DNS、清理 Hosts 可疑条目、重置 Winsock 与 TCP/IP。修复过程中网络会短暂中断，完成后需要重启电脑。\n\n是否继续？"),
        RepairFixIds.SetPublicDns => ("设置公共 DNS", "将把启用中的网卡 DNS 改为所选公共 DNS，覆盖原来的手动配置。是否继续？"),
        RepairFixIds.CleanHosts => ("清理 Hosts", "将删除指向内网 / 回环地址的敏感域名条目，并自动备份原文件。是否继续？"),
        RepairFixIds.DisableAdapter => ("禁用网卡", "禁用后该网卡上的网络会立即断开。是否继续？"),
        RepairFixIds.RestartAdapter => ("重启网卡", "网卡会先禁用再启用，网络会短暂中断。是否继续？"),
        RepairFixIds.RestoreDhcp => ("恢复 DHCP", "将释放现有地址并重新向路由器申请，网络会短暂中断。是否继续？"),
        _ => (fixId, null),
    };

    #endregion

    #region DNS 与适配器

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task ApplyDnsPresetAsync()
    {
        var preset = SelectedPreset;
        var adapter = SelectedAdapter;
        if (preset is null)
        {
            HasError = true;
            Message = "请先选择公共 DNS";
            return;
        }

        if (!Confirm(
                $"将把 {(adapter?.Enabled == true ? adapter.Name : "所有启用中的网卡")} 的 DNS 改为 "
                + $"{preset.Primary} / {preset.Secondary}。是否继续？",
                "设置公共 DNS"))
        {
            return;
        }

        await ExecuteFixAsync(
            RepairFixIds.SetPublicDns,
            "设置公共 DNS",
            () => _service.ApplyFixAsync(
                RepairFixIds.SetPublicDns,
                adapter?.Enabled == true ? adapter.Name : null,
                preset.Primary,
                preset.Secondary,
                _cts?.Token ?? CancellationToken.None)).ConfigureAwait(true);
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RestoreAutoDnsAsync()
    {
        var adapter = SelectedAdapter;
        if (!Confirm(
                $"将把 {(adapter?.Enabled == true ? adapter.Name : "所有启用中的网卡")} 的 DNS 恢复为 DHCP 自动获取。是否继续？",
                "恢复自动 DNS"))
        {
            return;
        }

        await ExecuteFixAsync(
            RepairFixIds.RestoreAutoDns,
            "恢复自动 DNS",
            () => _service.ApplyFixAsync(
                RepairFixIds.RestoreAutoDns,
                adapter?.Enabled == true ? adapter.Name : null,
                token: _cts?.Token ?? CancellationToken.None)).ConfigureAwait(true);
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task EnableAdapterAsync(AdapterRowItem? row)
    {
        var target = row ?? SelectedAdapter;
        if (target is null)
        {
            HasError = true;
            Message = "请先选择一个网络适配器";
            return;
        }

        await ExecuteFixAsync(
            RepairFixIds.EnableAdapter,
            "启用网卡",
            () => _service.ApplyFixAsync(
                RepairFixIds.EnableAdapter, target.Name, token: _cts?.Token ?? CancellationToken.None))
            .ConfigureAwait(true);
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task DisableAdapterAsync(AdapterRowItem? row)
    {
        var target = row ?? SelectedAdapter;
        if (target is null)
        {
            HasError = true;
            Message = "请先选择一个网络适配器";
            return;
        }

        if (!Confirm($"禁用「{target.Name}」后，该网卡上的网络会立即断开。是否继续？", "禁用网卡"))
            return;

        await ExecuteFixAsync(
            RepairFixIds.DisableAdapter,
            "禁用网卡",
            () => _service.ApplyFixAsync(
                RepairFixIds.DisableAdapter, target.Name, token: _cts?.Token ?? CancellationToken.None))
            .ConfigureAwait(true);
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RestartAdapterAsync(AdapterRowItem? row)
    {
        var target = row ?? SelectedAdapter;
        if (target is null)
        {
            HasError = true;
            Message = "请先选择一个网络适配器";
            return;
        }

        if (!Confirm($"将先禁用再启用「{target.Name}」，网络会短暂中断。是否继续？", "重启网卡"))
            return;

        await ExecuteFixAsync(
            RepairFixIds.RestartAdapter,
            "重启网卡",
            () => _service.ApplyFixAsync(
                RepairFixIds.RestartAdapter, target.Name, token: _cts?.Token ?? CancellationToken.None))
            .ConfigureAwait(true);
    }

    #endregion

    #region 代理 / Hosts / 记录

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task ClearProxyAsync()
    {
        await ExecuteFixAsync(
            RepairFixIds.ClearProxy,
            "关闭系统代理",
            () => _service.ApplyFixAsync(RepairFixIds.ClearProxy, token: _cts?.Token ?? CancellationToken.None))
            .ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task OpenProxySettingsAsync() =>
        await _service.ApplyFixAsync(RepairFixIds.OpenProxySettings)
            .ConfigureAwait(true);

    [RelayCommand]
    private void ClearOutput() => OutputText = string.Empty;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task CleanHostsAsync()
    {
        var (title, confirm) = FixMeta(RepairFixIds.CleanHosts);
        if (!Confirm(confirm, title))
            return;

        await ExecuteFixAsync(
            RepairFixIds.CleanHosts,
            title,
            () => _service.ApplyFixAsync(RepairFixIds.CleanHosts, token: _cts?.Token ?? CancellationToken.None))
            .ConfigureAwait(true);
    }

    [RelayCommand]
    private void OpenHostsFolder()
    {
        if (!string.IsNullOrWhiteSpace(HostsPath))
            HostServices.OpenFolder(HostsPath);
    }

    [RelayCommand]
    private void OpenBackupFolder()
    {
        try
        {
            Directory.CreateDirectory(NetworkRepairHistoryStore.HostsBackupDirectory);
            HostServices.OpenFolder(NetworkRepairHistoryStore.HostsBackupDirectory);
        }
        catch (Exception ex)
        {
            HasError = true;
            Message = $"无法打开备份目录：{ex.Message}";
        }
    }

    [RelayCommand]
    private void ClearHistory()
    {
        if (!Confirm("将清空修复历史记录（不会删除 hosts 备份文件）。是否继续？", "清空记录"))
            return;
        _service.ClearHistory();
        RefreshHistory();
        Message = "修复历史已清空";
    }

    [RelayCommand]
    private void CopyReport()
    {
        var builder = new StringBuilder();
        builder.AppendLine($"燧岚开发盒子 · 断网修复报告 {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        builder.AppendLine($"管理员权限：{(IsElevated ? "是" : "否")}");
        builder.AppendLine();

        builder.AppendLine("== 适配器 ==");
        foreach (var adapter in Adapters)
            builder.AppendLine($"{adapter.Name}｜{adapter.EnabledText}｜{adapter.StatusText}｜IP {adapter.Ipv4Text}｜网关 {adapter.GatewayText}｜DNS {adapter.DnsText}");
        builder.AppendLine();

        builder.AppendLine("== 诊断结果 ==");
        if (Checks.Count == 0)
            builder.AppendLine("尚未诊断");
        foreach (var check in Checks)
            builder.AppendLine($"[{check.StatusText}] {check.Title}：{check.Summary}" +
                (string.IsNullOrWhiteSpace(check.Detail) ? string.Empty : $"（{check.Detail}）"));
        builder.AppendLine();

        builder.AppendLine("== 系统代理 ==");
        builder.AppendLine(ProxySummary);
        builder.AppendLine();

        builder.AppendLine("== Hosts ==");
        builder.AppendLine(HostsSummary);
        builder.AppendLine();

        if (OutputText.Length > 0)
        {
            builder.AppendLine("== 修复记录 ==");
            builder.AppendLine(OutputText);
        }

        try
        {
            System.Windows.Clipboard.SetText(builder.ToString());
            Message = "诊断报告已复制到剪贴板";
            HasError = false;
        }
        catch (Exception ex)
        {
            HasError = true;
            Message = $"复制失败：{ex.Message}";
        }
    }

    #endregion

    #region 连通性测试

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task TestConnectivityAsync()
    {
        var target = ConnectivityTarget?.Trim();
        if (string.IsNullOrWhiteSpace(target))
        {
            ConnectivityTarget = "www.baidu.com";
            target = ConnectivityTarget;
        }

        IsBusy = true;
        ConnectivityResult = "测试中…";
        ConnectivityStateKey = "Info";
        try
        {
            var result = await _service.TestConnectivityAsync(target, _cts?.Token ?? CancellationToken.None)
                .ConfigureAwait(true);
            ConnectivityResult = $"{result.Target}：{result.Summary}";
            ConnectivityStateKey = result.Reachable ? "Ok" : "Error";
        }
        catch (OperationCanceledException)
        {
            ConnectivityResult = "测试已取消";
            ConnectivityStateKey = "Unknown";
        }
        catch (Exception ex)
        {
            ConnectivityResult = $"测试失败：{ex.Message}";
            ConnectivityStateKey = "Error";
        }
        finally
        {
            IsBusy = false;
        }
    }

    #endregion

    public void Dispose()
    {
        _disposed = true;
        try
        {
            _cts?.Cancel();
        }
        catch
        {
            // 关闭窗口路径
        }
        HostServices.SetPageStatus(string.Empty, ToolId);
    }
}

/// <summary>诊断清单的一行。</summary>
public sealed class DiagnosticCheckItem
{
    public DiagnosticCheckItem(DiagnosticCheckView source) => Source = source;

    public DiagnosticCheckView Source { get; }

    public string Title => Source.Title;
    public string Summary => Source.Summary;
    public string Detail => Source.Detail;
    public string FixId => Source.FixId;
    public string FixText => string.IsNullOrWhiteSpace(Source.FixText) ? "修复" : Source.FixText;
    public bool CanFix => !string.IsNullOrWhiteSpace(Source.FixId);
    public string StatusKey => Source.Status.ToString();
    public string StatusText => Source.Status switch
    {
        CheckStatus.Ok => "正常",
        CheckStatus.Info => "提示",
        CheckStatus.Warning => "警告",
        CheckStatus.Error => "异常",
        _ => "未知",
    };
}

/// <summary>适配器表格的一行。</summary>
public sealed class AdapterRowItem
{
    public AdapterRowItem(AdapterView source) => Source = source;

    public AdapterView Source { get; }

    public string Name => Source.Name;
    public string Description => Source.Description;
    public string EnabledText => Source.EnabledText;
    public string StatusText => Source.StatusText;
    public string Ipv4Text => string.IsNullOrWhiteSpace(Source.Ipv4Text) ? "—" : Source.Ipv4Text;
    public string GatewayText => string.IsNullOrWhiteSpace(Source.GatewayText) ? "—" : Source.GatewayText;
    public string DnsText => string.IsNullOrWhiteSpace(Source.DnsText) ? "自动（DHCP）" : Source.DnsText;
    public string MacAddress => string.IsNullOrWhiteSpace(Source.MacAddress) ? "—" : Source.MacAddress;
    public bool Enabled => Source.Enabled;
}

/// <summary>解析服务器列表的一行。</summary>
public sealed class DnsServerRowItem
{
    public DnsServerRowItem(DnsServerView source) => Source = source;

    public DnsServerView Source { get; }

    public string AdapterName => Source.AdapterName;
    public string ServersText => Source.ServersText;
    public string KindText => Source.IsPublic ? "公共 DNS" : "运营商 / 自定义";
    public string StateKey => Source.IsPublic ? "Ok" : "Info";
}

/// <summary>公共 DNS 预设。</summary>
public sealed class DnsPresetItem
{
    public required string Name { get; init; }
    public required string Primary { get; init; }
    public required string Secondary { get; init; }

    public string DisplayText => $"{Name}（{Primary} / {Secondary}）";
}

/// <summary>修复历史的一行。</summary>
public sealed class RepairHistoryItem
{
    public RepairHistoryItem(RepairHistoryEntry source) => Source = source;

    public RepairHistoryEntry Source { get; }

    public string TimeText => Source.TimeText;
    public string Title => Source.Title;
    public string Summary => Source.Summary;
    public string StateKey => Source.Succeeded ? "Ok" : "Error";
    public string StateText => Source.Succeeded ? "成功" : "失败";
    public string BackupPath => Source.BackupPath;
}