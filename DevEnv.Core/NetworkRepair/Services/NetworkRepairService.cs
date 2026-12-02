using System.Net.NetworkInformation;
using System.Net.Sockets;
using DevEnv.Core.LavaEnv.Services;
using DevEnv.Core.NetworkRepair.Models;
using DevEnv.Core.NetworkRepair.Native;

namespace DevEnv.Core.NetworkRepair.Services;

/// <summary>
/// 断网修复：一键诊断（连接 / 网关 / DNS / 代理 / Hosts / DNS 劫持）+ 常见故障修复。
/// 所有系统修改都通过 netsh / PowerShell / sc.exe 或注册表完成，不改动第三方软件；
/// 普通权限下会自动走提权子进程（<c>--network-repair-apply</c>）。
/// </summary>
public sealed class NetworkRepairService
{
    private readonly NetworkRepairHistoryStore _history = new();

    public bool IsElevated => ElevationHelper.IsAdministrator();

    /// <summary>当前生效的解析服务器。</summary>
    public IReadOnlyList<DnsServerView> GetDnsServers() => AdapterInspector.GetActiveDnsServers();

    public IReadOnlyList<AdapterView> GetAdapters() => AdapterInspector.GetAdapters();

    public ProxyStateView GetProxy() => ProxyInspector.GetSystemProxy();

    public HostsStateView GetHosts() =>
        HostsInspector.GetState(_history.Load()
            .FirstOrDefault(e => e.Succeeded && !string.IsNullOrEmpty(e.BackupPath))?.BackupPath);

    public IReadOnlyList<RepairHistoryEntry> GetHistory() => _history.Load();

    public void ClearHistory() => _history.Clear();

    #region 一键诊断

    /// <summary>逐项检查并给出结论。耗时集中在连通性测试，调用方应放到后台线程。</summary>
    public async Task<DiagnosticReport> DiagnoseAsync(
        IProgress<string>? progress = null,
        CancellationToken token = default)
    {
        var checks = new List<DiagnosticCheckView>();
        var adapters = await Task.Run(AdapterInspector.GetAdapters, token).ConfigureAwait(false);
        var enabledAdapters = adapters.Where(a => a.Enabled).ToList();
        // 优先用物理网卡判断联网；只剩虚拟网卡时（如仅 VPN 环境）再退回全部启用项
        var physicalEnabled = enabledAdapters.Where(IsPhysicalAdapter).ToList();
        var connectivityCandidates = physicalEnabled.Count > 0 ? physicalEnabled : enabledAdapters;

        // 1. 物理连接：有没有启用的网卡、有没有拿到地址
        progress?.Report("检查网络适配器…");
        var connected = connectivityCandidates
            .Where(a => a.StatusText == "已连接" && !string.IsNullOrWhiteSpace(a.Ipv4Text))
            .ToList();
        if (adapters.Count == 0)
        {
            checks.Add(Check("adapter", "网络适配器", CheckStatus.Error,
                "没有检测到网络适配器",
                "请确认网卡驱动正常；笔记本请检查无线开关。",
                RepairFixIds.FullRepair, "一键修复"));
        }
        else if (connected.Count == 0)
        {
            var disabled = adapters.Where(a => !a.Enabled).Select(a => a.Name).ToList();
            var upWithoutAddress = connectivityCandidates
                .Where(a => a.StatusText == "已连接")
                .Select(a => a.Name)
                .ToList();
            var summary = upWithoutAddress.Count > 0
                ? "网卡已连接但没有拿到 IP 地址"
                : "网络未连接（未插网线或未连 Wi-Fi）";
            var detail = disabled.Count > 0
                ? $"已禁用的适配器：{string.Join("、", disabled)}"
                : upWithoutAddress.Count > 0
                    ? "DHCP 没有分配到地址，路由器或上游网络可能异常。"
                    : "请检查网线、Wi-Fi 与路由器指示灯。";
            checks.Add(Check("adapter", "网络适配器", CheckStatus.Error,
                summary,
                detail,
                disabled.Count > 0 ? RepairFixIds.EnableAdapter : RepairFixIds.FullRepair,
                disabled.Count > 0 ? "启用被禁用的网卡" : "一键修复"));
        }
        else
        {
            checks.Add(Check("adapter", "网络适配器", CheckStatus.Ok,
                $"已连接：{string.Join("、", connected.Select(a => a.Name))}",
                string.Join("；", connected.Select(a => $"{a.Name} {a.Ipv4Text}"))));
        }

        // 2. 默认网关与网关连通性
        progress?.Report("测试网关连通性…");
        var gateway = connected
            .Select(a => a.GatewayText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .FirstOrDefault())
            .FirstOrDefault(g => !string.IsNullOrWhiteSpace(g));
        if (gateway is null)
            gateway = await Task.Run(AdapterInspector.GetDefaultGateway, token).ConfigureAwait(false);
        if (gateway is null)
        {
            checks.Add(Check("gateway", "默认网关", CheckStatus.Error,
                "没有默认网关",
                "网卡没有拿到 DHCP 地址，路由器或 DHCP 服务可能异常。",
                RepairFixIds.RestoreDhcp, "恢复 DHCP"));
        }
        else
        {
            var ping = await PingAsync(gateway, 1500, token).ConfigureAwait(false);
            checks.Add(ping.Reachable
                ? Check("gateway", "默认网关", CheckStatus.Ok, $"{gateway} 可达（{ping.ElapsedMs} ms）")
                : Check("gateway", "默认网关", CheckStatus.Error,
                    $"{gateway} 不可达",
                    "本机到路由器这一段不通，优先检查网线、Wi-Fi 与路由器。",
                    RepairFixIds.FullRepair, "一键修复"));
        }

        // 3. 外网连通性（DNS 解析 + HTTP 直连）
        progress?.Report("测试外网连通性…");
        var internet = await PingAsync("223.5.5.5", 2000, token).ConfigureAwait(false);
        if (!internet.Reachable)
        {
            var dnsPing = await PingAsync("www.baidu.com", 2000, token).ConfigureAwait(false);
            checks.Add(dnsPing.Reachable
                ? Check("internet", "外网连通性", CheckStatus.Warning,
                    "ICMP 被拦截但域名可解析",
                    "公网 IP 的 ICMP 探测被目标拦截，属正常现象；以浏览器能否打开网页为准。")
                : Check("internet", "外网连通性", CheckStatus.Error,
                    "无法访问外网",
                    "网关可达但公网不通，常见原因是代理残留、Winsock 损坏或路由器未联网。",
                    RepairFixIds.FullRepair, "一键修复"));
        }
        else
        {
            checks.Add(Check("internet", "外网连通性", CheckStatus.Ok,
                $"公网可达（{internet.ElapsedMs} ms）"));
        }

        // 4. DNS 解析
        progress?.Report("测试 DNS 解析…");
        var dnsResult = await ResolveAsync("www.baidu.com", token).ConfigureAwait(false);
        var dnsServers = await Task.Run(AdapterInspector.GetActiveDnsServers, token).ConfigureAwait(false);
        var autoDns = dnsServers.All(d => d.Servers.Count == 0);
        if (!dnsResult.Ok)
        {
            checks.Add(Check("dns", "DNS 解析", CheckStatus.Error,
                "域名解析失败",
                autoDns
                    ? "当前使用自动 DNS，但解析失败；可临时切换为公共 DNS 验证。"
                    : $"当前 DNS：{string.Join("；", dnsServers.Select(d => d.ServersText))}",
                RepairFixIds.SetPublicDns, "切换到公共 DNS"));
        }
        else if (dnsServers.Count > 0 && dnsServers.All(d => d.IsPublic))
        {
            checks.Add(Check("dns", "DNS 解析", CheckStatus.Ok,
                $"解析正常（{Math.Max(1, dnsResult.ElapsedMs)} ms），使用公共 DNS"));
        }
        else
        {
            checks.Add(Check("dns", "DNS 解析", CheckStatus.Ok,
                $"解析正常（{Math.Max(1, dnsResult.ElapsedMs)} ms）"));
        }

        // 5. 系统代理
        progress?.Report("检查系统代理…");
        var proxy = ProxyInspector.GetSystemProxy();
        if (proxy.Enabled && string.IsNullOrWhiteSpace(proxy.Server))
        {
            checks.Add(Check("proxy", "系统代理", CheckStatus.Warning,
                "代理已启用但没有填写服务器地址",
                "浏览器会先尝试一个无效代理，表现为网页长时间打不开。",
                RepairFixIds.ClearProxy, "关闭系统代理"));
        }
        else if (proxy.Enabled)
        {
            var reachable = await ProxyInspector.CanConnectProxyAsync(proxy.Server).ConfigureAwait(false);
            checks.Add(reachable
                ? Check("proxy", "系统代理", CheckStatus.Info,
                    $"已开启代理：{proxy.Server}",
                    "代理可用；如果代理软件已退出但这里仍然开启，就会表现为「能连 Wi-Fi 但打不开网页」。",
                    RepairFixIds.ClearProxy, "关闭系统代理")
                : Check("proxy", "系统代理", CheckStatus.Error,
                    $"代理不可用：{proxy.Server}",
                    "代理服务器连不上，浏览器会一直等待；代理软件已退出时请关闭系统代理。",
                    RepairFixIds.ClearProxy, "关闭系统代理"));
        }
        else if (proxy.HasResidue)
        {
            checks.Add(Check("proxy", "系统代理", CheckStatus.Warning,
                $"代理已关闭但残留地址 {proxy.Server}",
                "残留配置不会影响上网，但部分程序会读取它；可一键清理。",
                RepairFixIds.ClearProxy, "清理残留"));
        }
        else if (!string.IsNullOrWhiteSpace(proxy.AutoConfigUrl))
        {
            checks.Add(Check("proxy", "系统代理", CheckStatus.Info,
                $"使用 PAC 脚本：{proxy.AutoConfigUrl}",
                "如果 PAC 地址打不开，系统会长时间等待后回退直连。",
                RepairFixIds.ResetProxyPolicy, "恢复直连"));
        }
        else
        {
            checks.Add(Check("proxy", "系统代理", CheckStatus.Ok, "未使用系统代理"));
        }

        // 6. Hosts 改写
        progress?.Report("检查 Hosts…");
        var hosts = HostsInspector.GetState();
        if (hosts.SuspiciousCount > 0)
        {
            checks.Add(Check("hosts", "Hosts 文件", CheckStatus.Warning,
                hosts.Summary,
                "敏感域名被改写为内网 / 回环地址时，会出现「部分网站打不开、更新失败」。",
                RepairFixIds.CleanHosts, "清理可疑条目"));
        }
        else if (hosts.EntryCount > 0)
        {
            checks.Add(Check("hosts", "Hosts 文件", CheckStatus.Warning,
                $"存在 {hosts.EntryCount} 个改写条目",
                "如果列表里没有你添加过的记录，建议清理，避免旧记录让某些域名解析到错误地址。",
                RepairFixIds.CleanHosts, "清理改写条目"));
        }
        else
        {
            checks.Add(Check("hosts", "Hosts 文件", CheckStatus.Ok, "没有改写条目"));
        }

        // 7. DNS 劫持（本地解析到保留地址；系统解析可能阻塞，放到后台）
        progress?.Report("检查 DNS 劫持…");
        var hijackDomains = await Task.Run(
            () => ProxyInspector.DetectDnsHijack(["www.microsoft.com", "www.bing.com", "www.baidu.com"]),
            token).ConfigureAwait(false);
        checks.Add(hijackDomains.Count > 0
            ? Check("hijack", "DNS 劫持", CheckStatus.Warning,
                $"{hijackDomains.Count} 个域名被解析到内网或回环地址",
                string.Join("、", hijackDomains) + "；建议切换到可信的公共 DNS。",
                RepairFixIds.SetPublicDns, "切换公共 DNS")
            : Check("hijack", "DNS 劫持", CheckStatus.Ok, "未发现常见域名被劫持"));

        return new DiagnosticReport
        {
            Checks = checks,
            RequiresAdministrator = !ElevationHelper.IsAdministrator(),
        };
    }

    #endregion

    #region 修复动作

    /// <summary>
    /// 按修复 id 执行修复。诊断项里的 FixId 与界面的按钮共用这一入口。
    /// 返回结果会写入历史记录（失败也记，便于排查）。
    /// </summary>
    public async Task<RepairOutcome> ApplyFixAsync(
        string fixId,
        string? adapterName = null,
        string? primaryDns = null,
        string? secondaryDns = null,
        CancellationToken token = default)
    {
        var outcome = fixId switch
        {
            RepairFixIds.ResetWinsock => await ResetWinsockAsync(token).ConfigureAwait(false),
            RepairFixIds.ResetStackWinsock => await ResetStackAsync(includeTcpIp: false, token).ConfigureAwait(false),
            RepairFixIds.ResetStackFull => await ResetStackAsync(includeTcpIp: true, token).ConfigureAwait(false),
            RepairFixIds.ResetTcpIp => await ResetTcpIpAsync(token).ConfigureAwait(false),
            RepairFixIds.RenewDhcp => await RunStepsAsync("刷新地址租约",
                [Step("更新 IP 地址", "ipconfig", "/renew", timeoutMs: 45_000)],
                elevated: true, token).ConfigureAwait(false),
            RepairFixIds.FlushDns => await RunStepsAsync("刷新 DNS 缓存",
                [Step("刷新 DNS 缓存", "ipconfig", "/flushdns")],
                elevated: false, token).ConfigureAwait(false),
            RepairFixIds.RegisterDns => await RunStepsAsync("重新注册 DNS",
                [Step("重新注册 DNS", "ipconfig", "/registerdns", timeoutMs: 45_000)],
                elevated: true, token).ConfigureAwait(false),
            RepairFixIds.DisableHardcodedDns => await SetDnsAsync(null, null, null, token).ConfigureAwait(false),
            RepairFixIds.ClearProxy => await ClearProxyAsync(token).ConfigureAwait(false),
            RepairFixIds.ResetProxyPolicy => await ResetProxyPolicyAsync(token).ConfigureAwait(false),
            RepairFixIds.OpenProxySettings => OpenProxySettings(),
            RepairFixIds.CleanHosts => await CleanHostsAsync(token).ConfigureAwait(false),
            RepairFixIds.RestoreDhcp => await RunStepsAsync("恢复 DHCP 地址",
                [Step("释放地址", "ipconfig", "/release", timeoutMs: 45_000),
                 Step("重新获取地址", "ipconfig", "/renew", timeoutMs: 45_000)],
                elevated: true, token).ConfigureAwait(false),
            RepairFixIds.SetPublicDns => await SetDnsAsync(adapterName, primaryDns, secondaryDns, token)
                .ConfigureAwait(false),
            RepairFixIds.RestoreAutoDns => await SetDnsAsync(adapterName, null, null, token)
                .ConfigureAwait(false),
            RepairFixIds.EnableAdapter => await SwitchAdapterAsync(adapterName, enable: true, token)
                .ConfigureAwait(false),
            RepairFixIds.DisableAdapter => await SwitchAdapterAsync(adapterName, enable: false, token)
                .ConfigureAwait(false),
            RepairFixIds.RestartAdapter => await RestartAdapterAsync(adapterName, token).ConfigureAwait(false),
            RepairFixIds.FullRepair => await FullRepairAsync(token).ConfigureAwait(false),
            _ => RepairOutcome.Fail("修复", $"未知的修复动作：{fixId}"),
        };

        // 「打开代理设置」只是跳转，不写修复历史
        if (fixId != RepairFixIds.OpenProxySettings)
            Record(outcome);
        return outcome;
    }

    private void Record(RepairOutcome outcome)
    {
        var backup = outcome.Actions
            .FirstOrDefault(a => a.Detail.Contains("备份：", StringComparison.Ordinal))?
            .Detail.Split("备份：", StringSplitOptions.RemoveEmptyEntries).LastOrDefault()?.Trim()
            ?? string.Empty;

        _history.Add(new RepairHistoryEntry
        {
            Title = outcome.Title,
            Succeeded = outcome.Succeeded,
            Summary = outcome.Summary,
            BackupPath = backup,
        });
    }

    /// <summary>网络协议与 DNS 页的「立即生效」组合：重置 Winsock + TCP/IP + 刷新缓存。</summary>
    public async Task<RepairOutcome> ResetStackAsync(bool includeTcpIp, CancellationToken token = default)
    {
        var steps = new List<RepairStepRequest>
        {
            Step("重置 Winsock", "netsh", "winsock reset", timeoutMs: 90_000),
        };
        if (includeTcpIp)
            steps.Add(Step("重置 TCP/IP", "netsh", "int ip reset", timeoutMs: 90_000));
        steps.Add(Step("刷新 DNS 缓存", "ipconfig", "/flushdns"));

        return await RunStepsAsync(includeTcpIp ? "重置网络协议" : "重置 Winsock", steps,
            elevated: true, token).ConfigureAwait(false);
    }

    /// <summary>一键修复：恢复 DHCP + 关闭代理 + 清理 Hosts + 重置协议 + 刷新 DNS；完全离线时再启用被禁用的网卡。</summary>
    public async Task<RepairOutcome> FullRepairAsync(CancellationToken token = default)
    {
        var steps = new List<RepairStepRequest>();

        var adapters = AdapterInspector.GetAdapters();
        var hasConnected = adapters.Any(a =>
            a.Enabled && a.StatusText == "已连接" && !string.IsNullOrWhiteSpace(a.Ipv4Text));
        var disabled = adapters.Where(a => !a.Enabled).ToList();
        if (!hasConnected)
        {
            // 已经联网时不碰网卡，避免顺手启用蓝牙 / 虚拟网卡；
            // 完全离线时才尝试把被禁用的网卡拉起来。
            foreach (var adapter in disabled
                         .Where(IsPhysicalAdapter)
                         .Take(3))
            {
                steps.Add(new RepairStepRequest
                {
                    Id = $"启用网卡 {adapter.Name}",
                    Kind = "adapter",
                    Adapter = adapter.Name,
                    Arguments = "enable",
                });
            }
        }

        steps.Add(Step("重新获取地址", "ipconfig", "/renew", timeoutMs: 60_000));
        steps.Add(Step("刷新 DNS 缓存", "ipconfig", "/flushdns"));
        steps.Add(new RepairStepRequest { Id = "重置 Winsock", Kind = "command", FileName = "netsh", Arguments = "winsock reset", TimeoutMs = 90_000 });
        steps.Add(new RepairStepRequest { Id = "重置 TCP/IP", Kind = "command", FileName = "netsh", Arguments = "int ip reset", TimeoutMs = 90_000 });
        steps.Add(new RepairStepRequest { Id = "清理 Hosts 可疑条目", Kind = "hosts" });

        // 代理清理只改当前用户注册表，提权子进程里改的是管理员账户，必须留在主进程做
        var proxy = ProxyInspector.GetSystemProxy();
        var outcome = await RunStepsAsync("一键修复", steps, elevated: true, token).ConfigureAwait(false);

        var proxyOutcome = proxy.Enabled || proxy.HasResidue
            ? await ClearProxyAsync(token).ConfigureAwait(false)
            : null;

        if (proxyOutcome is null)
            return outcome;

        var actions = outcome.Actions.Concat(proxyOutcome.Actions).ToList();
        return new RepairOutcome
        {
            Title = "一键修复",
            Succeeded = outcome.Succeeded && proxyOutcome.Succeeded,
            Summary = outcome.Succeeded && proxyOutcome.Succeeded
                ? "已完成全部修复，建议重启电脑让 Winsock 重置生效"
                : "部分操作失败，请查看明细",
            Actions = actions,
            RequiresRestart = true,
        };
    }

    private async Task<RepairOutcome> ResetWinsockAsync(CancellationToken token)
    {
        var outcome = await RunStepsAsync("重置 Winsock",
            [Step("重置 Winsock", "netsh", "winsock reset", timeoutMs: 90_000)],
            elevated: true, token).ConfigureAwait(false);
        return outcome with { RequiresRestart = outcome.Succeeded };
    }

    private async Task<RepairOutcome> ResetTcpIpAsync(CancellationToken token)
    {
        var outcome = await RunStepsAsync("重置 TCP/IP",
            [Step("重置 TCP/IP", "netsh", "int ip reset", timeoutMs: 90_000)],
            elevated: true, token).ConfigureAwait(false);
        return outcome with { RequiresRestart = outcome.Succeeded };
    }

    private async Task<RepairOutcome> ClearProxyAsync(CancellationToken token)
    {
        var actions = new List<RepairActionView>();
        var ok = true;
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Internet Settings", writable: true);
            if (key is null)
            {
                actions.Add(new RepairActionView
                {
                    Title = "关闭系统代理",
                    Detail = "无法打开 Internet 设置注册表",
                    Succeeded = false,
                });
                ok = false;
            }
            else
            {
                key.SetValue("ProxyEnable", 0, Microsoft.Win32.RegistryValueKind.DWord);
                if (key.GetValue("ProxyServer") is not null)
                    key.DeleteValue("ProxyServer", throwOnMissingValue: false);
                actions.Add(new RepairActionView
                {
                    Title = "关闭系统代理",
                    Detail = "已关闭 ProxyEnable 并清除代理地址",
                    Succeeded = true,
                });
            }
        }
        catch (Exception ex)
        {
            ok = false;
            actions.Add(new RepairActionView
            {
                Title = "关闭系统代理",
                Detail = ex.Message,
                Succeeded = false,
            });
        }

        // 通知 WinINET（Edge / Chrome / 系统组件）立即刷新代理配置
        try
        {
            InternetRefreshNative.RefreshProxySettings();
            actions.Add(new RepairActionView
            {
                Title = "刷新代理配置",
                Detail = "已通知系统重新加载 Internet 设置",
                Succeeded = true,
            });
        }
        catch
        {
            // 刷新失败不影响注册表已改的事实，重启浏览器即可
        }

        await Task.Yield();
        return new RepairOutcome
        {
            Title = "关闭系统代理",
            Succeeded = ok,
            Summary = ok ? "系统代理已关闭，浏览器重新打开后生效" : "关闭系统代理失败",
            Actions = actions,
        };
    }

    private async Task<RepairOutcome> ResetProxyPolicyAsync(CancellationToken token)
    {
        var actions = new List<RepairActionView>();
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Internet Settings", writable: true);
            key?.DeleteValue("AutoConfigURL", throwOnMissingValue: false);
            key?.SetValue("AutoDetect", 1, Microsoft.Win32.RegistryValueKind.DWord);
            InternetRefreshNative.RefreshProxySettings();
            actions.Add(new RepairActionView
            {
                Title = "恢复直连",
                Detail = "已清除 PAC 地址，并开启自动检测设置",
                Succeeded = true,
            });
        }
        catch (Exception ex)
        {
            actions.Add(new RepairActionView
            {
                Title = "恢复直连",
                Detail = ex.Message,
                Succeeded = false,
            });
        }

        await Task.Yield();
        return new RepairOutcome
        {
            Title = "恢复直连",
            Succeeded = actions.All(a => a.Succeeded),
            Summary = actions.All(a => a.Succeeded) ? "已清除 PAC 代理脚本" : "清理 PAC 失败",
            Actions = actions,
        };
    }

    private static RepairOutcome OpenProxySettings()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "rundll32.exe",
                Arguments = "inetcpl.cpl,Control_RunDLL",
                UseShellExecute = true,
            });
            return new RepairOutcome
            {
                Title = "打开代理设置",
                Succeeded = true,
                Summary = "已打开「Internet 属性 → 连接 → 局域网设置」",
            };
        }
        catch (Exception ex)
        {
            return RepairOutcome.Fail("打开代理设置", ex.Message);
        }
    }

    private async Task<RepairOutcome> CleanHostsAsync(CancellationToken token)
    {
        await Task.Yield();
        try
        {
            var (changed, backupPath) = HostsInspector.Clean(backup: true);
            return new RepairOutcome
            {
                Title = "清理 Hosts",
                Succeeded = true,
                Summary = changed
                    ? "已移除敏感域名改写条目，原文件已备份"
                    : "Hosts 没有需要清理的敏感改写条目",
                Actions =
                [
                    new RepairActionView
                    {
                        Title = "清理 Hosts 改写条目",
                        Detail = changed ? $"备份：{backupPath}" : "无需修改",
                        Succeeded = true,
                    },
                ],
            };
        }
        catch (UnauthorizedAccessException)
        {
            var elevated = await RunStepsAsync("清理 Hosts",
                [new RepairStepRequest { Id = "清理 Hosts 改写条目", Kind = "hosts" }],
                elevated: true, token).ConfigureAwait(false);
            return elevated;
        }
        catch (Exception ex)
        {
            return RepairOutcome.Fail("清理 Hosts", ex.Message);
        }
    }

    private async Task<RepairOutcome> SetDnsAsync(
        string? adapterName,
        string? primary,
        string? secondary,
        CancellationToken token)
    {
        var targets = AdapterInspector.GetAdapters()
            .Where(a => a.Enabled && (string.IsNullOrWhiteSpace(adapterName) || a.Name == adapterName))
            .Select(a => a.Name)
            .ToList();
        if (targets.Count == 0)
            return RepairOutcome.Fail("设置 DNS", "没有找到可用的网络适配器");

        var steps = new List<RepairStepRequest>();
        foreach (var name in targets)
        {
            steps.Add(new RepairStepRequest
            {
                Id = primary is null ? "恢复自动 DNS" : "设置 DNS",
                Kind = "dns",
                Adapter = name,
                Primary = primary ?? string.Empty,
                Secondary = secondary ?? string.Empty,
            });
        }

        var outcome = await RunStepsAsync(
            primary is null ? "恢复自动 DNS" : "设置公共 DNS",
            steps, elevated: true, token).ConfigureAwait(false);
        return outcome;
    }

    private async Task<RepairOutcome> SwitchAdapterAsync(
        string? adapterName,
        bool enable,
        CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(adapterName))
            return RepairOutcome.Fail(enable ? "启用网卡" : "禁用网卡", "未指定网络适配器");

        var outcome = await RunStepsAsync(
            enable ? "启用网卡" : "禁用网卡",
            [new RepairStepRequest
            {
                Id = (enable ? "启用 " : "禁用 ") + adapterName,
                Kind = "adapter",
                Adapter = adapterName,
                Arguments = enable ? "enable" : "disable",
            }],
            elevated: true, token).ConfigureAwait(false);
        return outcome;
    }

    private async Task<RepairOutcome> RestartAdapterAsync(string? adapterName, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(adapterName))
            return RepairOutcome.Fail("重启网卡", "未指定网络适配器");

        var disabled = await RunStepsAsync("重启网卡",
            [new RepairStepRequest
             {
                 Id = "禁用 " + adapterName,
                 Kind = "adapter",
                 Adapter = adapterName,
                 Arguments = "disable",
             }],
            elevated: true, token).ConfigureAwait(false);
        if (!disabled.Succeeded)
            return disabled;

        var enabled = await RunStepsAsync("重启网卡",
            [new RepairStepRequest
             {
                 Id = "启用 " + adapterName,
                 Kind = "adapter",
                 Adapter = adapterName,
                 Arguments = "enable",
             }],
            elevated: true, token).ConfigureAwait(false);

        return new RepairOutcome
        {
            Title = "重启网卡",
            Succeeded = enabled.Succeeded,
            Summary = enabled.Succeeded
                ? $"{adapterName} 已重新启用"
                : "禁用成功但启用失败，请在网络连接里手动启用",
            Actions = disabled.Actions.Concat(enabled.Actions).ToList(),
        };
    }

    /// <summary>执行一组步骤：提权动作走管理员子进程，普通动作直接跑。</summary>
    private async Task<RepairOutcome> RunStepsAsync(
        string title,
        IReadOnlyList<RepairStepRequest> steps,
        bool elevated,
        CancellationToken token)
    {
        if (steps.Count == 0)
            return RepairOutcome.Fail(title, "没有可执行的操作");

        if (elevated && !ElevationHelper.IsAdministrator())
        {
            var result = await NetworkRepairElevation.RunElevatedAsync(title, steps, token)
                .ConfigureAwait(false);
            return result;
        }

        var actions = new List<RepairActionView>();
        var requiresRestart = false;
        foreach (var step in steps)
        {
            if (step.Kind is "dns" or "adapter" or "hosts")
            {
                // 这几类直接在当前进程执行（未提权时由上面的分支接管）
                var (ok, detail, restart) = NetworkRepairElevation.ExecuteLocalStep(step);
                actions.Add(new RepairActionView
                {
                    Title = string.IsNullOrWhiteSpace(step.Id) ? step.FileName : step.Id,
                    Detail = detail,
                    Succeeded = ok,
                });
                requiresRestart |= restart;
                continue;
            }

            var command = await NetworkRepairRunner
                .RunAsync(step.FileName, step.Arguments, step.TimeoutMs, token)
                .ConfigureAwait(false);
            actions.Add(new RepairActionView
            {
                Title = string.IsNullOrWhiteSpace(step.Id)
                    ? NetworkRepairElevation.StepCommandLine(step)
                    : step.Id,
                Detail = command.Succeeded
                    ? (FirstLine(command.Output) ?? "成功")
                    : (FirstLine(command.Output) ?? command.OneLineOutput),
                Succeeded = command.Succeeded,
            });
            if (command.Succeeded
                && (step.Arguments.Contains("winsock", StringComparison.OrdinalIgnoreCase)
                    || step.Arguments.Contains("ip reset", StringComparison.OrdinalIgnoreCase)))
            {
                requiresRestart = true;
            }
        }

        var succeeded = actions.Count > 0 && actions.All(a => a.Succeeded);
        return new RepairOutcome
        {
            Title = title,
            Succeeded = succeeded,
            Summary = succeeded
                ? (requiresRestart ? "操作完成，部分改动需要重启电脑后生效" : "操作完成")
                : $"部分操作失败：{actions.FirstOrDefault(a => !a.Succeeded)?.Detail ?? "未知原因"}",
            Actions = actions,
            RequiresRestart = requiresRestart,
        };
    }

    /// <summary>粗略排除蓝牙、虚拟网卡与 VPN 适配器，自动启用时只碰物理网卡。</summary>
    private static bool IsPhysicalAdapter(AdapterView adapter)
    {
        var text = adapter.Name + " " + adapter.Description;
        string[] excluded =
        [
            "bluetooth", "蓝牙", "vmware", "virtualbox", "hyper-v", "vethernet",
            "tap-", "tap ", "wintun", "wireguard", "vpn", "loopback", "npcap",
        ];
        return !excluded.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
    }

    private static string? FirstLine(string? output)
    {
        if (string.IsNullOrWhiteSpace(output))
            return null;
        return output
            .Replace("\r", "\n")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault();
    }

    private static RepairStepRequest Step(
        string id,
        string fileName,
        string arguments,
        int timeoutMs = 30_000) => new()
    {
        Id = id,
        Kind = "command",
        FileName = fileName,
        Arguments = arguments,
        TimeoutMs = timeoutMs,
    };

    #endregion

    #region 探测

    /// <summary>Ping 一个主机（IP 或域名），返回是否可达与耗时。</summary>
    public static async Task<(bool Reachable, long ElapsedMs)> PingAsync(
        string host,
        int timeoutMs,
        CancellationToken token = default)
    {
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(host, timeoutMs).WaitAsync(token).ConfigureAwait(false);
            return reply.Status == IPStatus.Success
                ? (true, reply.RoundtripTime)
                : (false, timeoutMs);
        }
        catch
        {
            return (false, timeoutMs);
        }
    }

    /// <summary>解析域名，返回是否成功与耗时。</summary>
    public static async Task<(bool Ok, long ElapsedMs)> ResolveAsync(
        string host,
        CancellationToken token = default)
    {
        var started = Environment.TickCount64;
        try
        {
            var addresses = await System.Net.Dns.GetHostAddressesAsync(host, token).ConfigureAwait(false);
            var elapsed = Environment.TickCount64 - started;
            return (addresses.Length > 0, elapsed);
        }
        catch
        {
            return (false, Environment.TickCount64 - started);
        }
    }

    /// <summary>连通性测试（用于「连接与路由」页的测试按钮）。</summary>
    public async Task<ConnectivityResultView> TestConnectivityAsync(
        string target,
        CancellationToken token = default)
    {
        if (System.Net.IPAddress.TryParse(target, out _))
        {
            var ping = await PingAsync(target, 2500, token).ConfigureAwait(false);
            return new ConnectivityResultView
            {
                Target = target,
                Reachable = ping.Reachable,
                ElapsedMs = ping.ElapsedMs,
                Summary = ping.Reachable ? $"可达，{ping.ElapsedMs} ms" : "不可达",
            };
        }

        var resolve = await ResolveAsync(target, token).ConfigureAwait(false);
        if (!resolve.Ok)
        {
            return new ConnectivityResultView
            {
                Target = target,
                Reachable = false,
                ElapsedMs = resolve.ElapsedMs,
                Summary = "域名解析失败",
            };
        }

        var tcp = await TestTcpAsync(target, 443, 3000, token).ConfigureAwait(false);
        return new ConnectivityResultView
        {
            Target = target,
            Reachable = tcp.Ok,
            ElapsedMs = resolve.ElapsedMs + tcp.ElapsedMs,
            Summary = tcp.Ok
                ? $"解析 {resolve.ElapsedMs} ms，443 端口连通 {tcp.ElapsedMs} ms"
                : $"能解析（{resolve.ElapsedMs} ms）但 443 端口不通",
        };
    }

    private static async Task<(bool Ok, long ElapsedMs)> TestTcpAsync(
        string host,
        int port,
        int timeoutMs,
        CancellationToken token)
    {
        var started = Environment.TickCount64;
        try
        {
            using var client = new TcpClient();
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
            cts.CancelAfter(timeoutMs);
            await client.ConnectAsync(host, port, cts.Token).ConfigureAwait(false);
            return (client.Connected, Environment.TickCount64 - started);
        }
        catch
        {
            return (false, Environment.TickCount64 - started);
        }
    }

    #endregion

    private static DiagnosticCheckView Check(
        string key,
        string title,
        CheckStatus status,
        string summary,
        string detail = "",
        string fixId = "",
        string fixText = "") => new()
        {
            Key = key,
            Title = title,
            Status = status,
            Summary = summary,
            Detail = detail,
            FixId = fixId,
            FixText = fixText,
        };
}