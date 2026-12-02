namespace DevEnv.Core.NetworkRepair.Models;

/// <summary>断网修复页签。</summary>
public enum RepairTab
{
    /// <summary>一键诊断：网络连接、网关、DNS、代理、系统代理与 Winsock 等常见断网原因。</summary>
    Diagnose,

    /// <summary>网络协议：重置 Winsock / TCP/IP，刷新地址租约与 DNS 缓存。</summary>
    Stack,

    /// <summary>DNS 与 Hosts：当前解析服务器、常用公共 DNS 切换、Hosts 内容检查。</summary>
    Dns,

    /// <summary>代理与 Hosts 劫持：系统代理、PAC、Hosts 中可疑条目与 DNS 劫持检测。</summary>
    Proxy,

    /// <summary>连接与路由：默认路由、网关连通性与外网连通性测试。</summary>
    Route,

    /// <summary>网络适配器：启用 / 禁用网卡、静态 DNS / IP 与 DHCP 恢复。</summary>
    Adapters,

    /// <summary>修复记录与备份还原。</summary>
    History,
}

/// <summary>检测 / 修复结果等级。</summary>
public enum CheckStatus
{
    /// <summary>正常。</summary>
    Ok,

    /// <summary>提示信息，不影响联网。</summary>
    Info,

    /// <summary>警告：能联网但存在隐患（如 Hosts 条目偏多、代理残留）。</summary>
    Warning,

    /// <summary>异常：当前大概率无法正常联网。</summary>
    Error,

    /// <summary>无法判断（缺少权限或命令不可用）。</summary>
    Unknown,
}

/// <summary>一次可视操作（命令 / 文件写入）在界面上回显的一行。</summary>
public sealed class RepairActionView
{
    public required string Title { get; init; }
    public required string Detail { get; init; }
    public bool Succeeded { get; init; }
}

/// <summary>诊断项的一句话结果，展示在检查清单与总览里。</summary>
public sealed class DiagnosticCheckView
{
    public required string Key { get; init; }
    public required string Title { get; init; }
    public required CheckStatus Status { get; init; }
    public required string Summary { get; init; }
    public string Detail { get; init; } = string.Empty;

    /// <summary>该项对应的修复动作（空表示只提示，不支持自动修复）。</summary>
    public string FixId { get; init; } = string.Empty;

    /// <summary>修复按钮文案，空表示健康无需修复。</summary>
    public string FixText { get; init; } = string.Empty;
}

/// <summary>诊断报告。健康评分与问题数都由检查项推导，不额外维护。</summary>
public sealed class DiagnosticReport
{
    public DateTime Timestamp { get; init; } = DateTime.Now;
    public IReadOnlyList<DiagnosticCheckView> Checks { get; init; } = [];
    public bool RequiresAdministrator { get; init; }

    public int ProblemCount => Checks.Count(c => c.Status is CheckStatus.Error or CheckStatus.Warning);

    public int ErrorCount => Checks.Count(c => c.Status == CheckStatus.Error);

    public int WarningCount => Checks.Count(c => c.Status == CheckStatus.Warning);

    /// <summary>健康度 0~100：错误项扣 20 分，警告项扣 8 分。</summary>
    public int HealthScore
    {
        get
        {
            var score = 100 - ErrorCount * 20 - WarningCount * 8;
            return Math.Clamp(score, 0, 100);
        }
    }

    public CheckStatus OverviewStatus =>
        ErrorCount > 0 ? CheckStatus.Error
        : WarningCount > 0 ? CheckStatus.Warning
        : CheckStatus.Ok;

    public string OverviewText => OverviewStatus switch
    {
        CheckStatus.Error => $"发现 {ErrorCount} 个导致无法联网的问题",
        CheckStatus.Warning => $"可以联网，但存在 {WarningCount} 个隐患",
        _ => "网络状态正常",
    };
}

/// <summary>修复操作标识，供界面按 id 触发（诊断项里的 FixId 也用这些值）。</summary>
public static class RepairFixIds
{
    public const string ResetWinsock = "reset-winsock";
    public const string ResetStackWinsock = "reset-stack-winsock";
    public const string ResetStackFull = "reset-stack-full";
    public const string ResetTcpIp = "reset-tcpip";
    public const string RenewDhcp = "renew-dhcp";
    public const string FlushDns = "flush-dns";
    public const string RegisterDns = "register-dns";
    public const string DisableHardcodedDns = "disable-hardcoded-dns";
    public const string ClearProxy = "clear-proxy";
    public const string ResetProxyPolicy = "reset-proxy-policy";
    public const string CleanHosts = "clean-hosts";
    public const string OpenProxySettings = "open-proxy-settings";
    public const string RestoreDhcp = "restore-dhcp";
    public const string SetPublicDns = "set-public-dns";
    public const string RestoreAutoDns = "restore-auto-dns";
    public const string EnableAdapter = "enable-adapter";
    public const string DisableAdapter = "disable-adapter";
    public const string RestartAdapter = "restart-adapter";
    public const string FullRepair = "full-repair";
}

/// <summary>一条网络适配器（启用的与已禁用的都会列出，便于「修复断网」时重新启用）。</summary>
public sealed class AdapterView
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public bool Enabled { get; init; }
    public string MacAddress { get; init; } = string.Empty;
    public string StatusText { get; init; } = string.Empty;

    /// <summary>IPv4 地址（多个用逗号分隔）。</summary>
    public string Ipv4Text { get; init; } = string.Empty;

    /// <summary>默认网关。</summary>
    public string GatewayText { get; init; } = string.Empty;

    /// <summary>解析服务器。</summary>
    public string DnsText { get; init; } = string.Empty;

    public bool HasDefaultGateway => !string.IsNullOrWhiteSpace(GatewayText);

    public string EnabledText => Enabled ? "已启用" : "已禁用";
}

/// <summary>当前生效的解析服务器。</summary>
public sealed class DnsServerView
{
    public required string AdapterName { get; init; }
    public required IReadOnlyList<string> Servers { get; init; }
    public bool IsPublic { get; init; }

    public string ServersText => Servers.Count == 0 ? "自动（DHCP）" : string.Join("，", Servers);
}

/// <summary>系统代理状态。</summary>
public sealed class ProxyStateView
{
    /// <summary>是否启用系统代理。</summary>
    public bool Enabled { get; init; }

    /// <summary>代理服务器，形如 <c>127.0.0.1:7890</c>。</summary>
    public string Server { get; init; } = string.Empty;

    public string Bypass { get; init; } = string.Empty;

    /// <summary>自动配置脚本（PAC）地址。</summary>
    public string AutoConfigUrl { get; init; } = string.Empty;

    /// <summary>「使用设置脚本」是否开启。</summary>
    public bool AutoDetect { get; init; }

    /// <summary>是否存在代理残留（关闭了代理但注册表里还留着服务器地址）。</summary>
    public bool HasResidue => !Enabled && !string.IsNullOrWhiteSpace(Server);
}

/// <summary>Hosts 文件概况。</summary>
public sealed class HostsStateView
{
    public required string Path { get; init; }

    /// <summary>有没有被 Hosts 重定向的条目（排除 localhost 等本机条目）。</summary>
    public int EntryCount { get; init; }

    /// <summary>指向微软 / 常用服务域名却被改写为非常规地址的条目数。</summary>
    public int SuspiciousCount { get; init; }

    public string Summary { get; init; } = string.Empty;

    /// <summary>上一个自动备份的文件（清理前自动写入历史目录）。</summary>
    public string LastBackupPath { get; init; } = string.Empty;
}

/// <summary>一次修复操作的执行结果。</summary>
public sealed record RepairOutcome
{
    public required string Title { get; init; }
    public bool Succeeded { get; init; }
    public string Summary { get; init; } = string.Empty;
    public IReadOnlyList<RepairActionView> Actions { get; init; } = [];

    /// <summary>需要重启电脑后才生效（如 Winsock 重置）。</summary>
    public bool RequiresRestart { get; init; }

    public static RepairOutcome Fail(string title, string error) =>
        new() { Title = title, Succeeded = false, Summary = error };
}

/// <summary>修复历史记录的一项（持久化到网络修复历史文件）。</summary>
public sealed class RepairHistoryEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public DateTime Timestamp { get; set; } = DateTime.Now;

    /// <summary>操作标题，如「重置 Winsock」。</summary>
    public string Title { get; set; } = string.Empty;

    public bool Succeeded { get; set; }

    public string Summary { get; set; } = string.Empty;

    /// <summary>操作前留下的备份文件（如 hosts 备份），没有则为空。</summary>
    public string BackupPath { get; set; } = string.Empty;

    /// <summary>便于界面直接展示的时间文案。</summary>
    public string TimeText => Timestamp.ToString("yyyy-MM-dd HH:mm:ss");
}

/// <summary>连通性测试结果。</summary>
public sealed class ConnectivityResultView
{
    public required string Target { get; init; }
    public bool Reachable { get; init; }
    public long ElapsedMs { get; init; }
    public string Summary { get; init; } = string.Empty;
}