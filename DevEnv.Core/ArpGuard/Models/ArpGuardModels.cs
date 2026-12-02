using System.Text.Json.Serialization;

namespace DevEnv.Core.ArpGuard.Models;

/// <summary>ARP 事件级别。</summary>
public enum ArpThreatLevel
{
    Info = 0,
    Warning = 1,
    Danger = 2,
}

/// <summary>ARP 防护识别到的事件类型。</summary>
public enum ArpThreatKind
{
    /// <summary>网关 IP 对应的 MAC 与基线不一致（最典型的 ARP 欺骗特征）。</summary>
    GatewayMacChanged,

    /// <summary>网关邻居项暂时不在 ARP 表中。</summary>
    GatewayMissing,

    /// <summary>已绑定的 IP 出现了不同 MAC。</summary>
    BindingMacChanged,

    /// <summary>已绑定的 IP 从静态条目退回了动态条目。</summary>
    BindingNotStatic,

    /// <summary>已绑定的 IP 当前不在 ARP 表中。</summary>
    BindingMissing,

    /// <summary>同一 MAC 同时对应多个 IP（ARP 欺骗 / 代理 ARP 的常见特征）。</summary>
    SharedMac,

    /// <summary>邻居项使用了组播、广播或不完整的 MAC。</summary>
    InvalidMac,
}

/// <summary>一条受信任的静态 ARP 绑定。</summary>
public sealed class ArpBinding
{
    public int InterfaceIndex { get; set; }
    public string InterfaceName { get; set; } = string.Empty;
    public string IpAddress { get; set; } = string.Empty;
    public string MacAddress { get; set; } = string.Empty;
    public bool IsGateway { get; set; }
    public DateTime BoundAt { get; set; } = DateTime.Now;

    /// <summary>绑定标识（接口 + IP）。</summary>
    [JsonIgnore]
    public string Key => BindingKey(InterfaceIndex, IpAddress);

    public static string BindingKey(int interfaceIndex, string ipAddress) =>
        $"{interfaceIndex}|{ipAddress}";
}

/// <summary>网关 MAC 基线：用于发现“网关 MAC 变了”这一类欺骗。</summary>
public sealed class ArpGatewayBaseline
{
    public int InterfaceIndex { get; set; }
    public string GatewayIp { get; set; } = string.Empty;
    public string MacAddress { get; set; } = string.Empty;
    public DateTime LearnedAt { get; set; } = DateTime.Now;

    public static string BaselineKey(int interfaceIndex, string ipAddress) =>
        $"{interfaceIndex}|{ipAddress}";
}

/// <summary>ARP 防护设置，持久化到 文档\FNSoftware\DevEnv\ArpGuard\settings.json。</summary>
public sealed class ArpGuardSettings
{
    /// <summary>程序启动时自动开启监控。</summary>
    public bool AutoStart { get; set; } = true;

    /// <summary>发现网关 / 绑定被改写时，自动重新写回静态绑定（需要管理员权限）。</summary>
    public bool AutoRepair { get; set; }

    /// <summary>检测到威胁时弹托盘气泡。</summary>
    public bool Notify { get; set; } = true;

    /// <summary>检测间隔（秒）。</summary>
    public int IntervalSeconds { get; set; } = 5;

    public List<ArpBinding> Bindings { get; set; } = [];

    public List<ArpGatewayBaseline> Gateways { get; set; } = [];

    public ArpGuardSettings Clone() => new()
    {
        AutoStart = AutoStart,
        AutoRepair = AutoRepair,
        Notify = Notify,
        IntervalSeconds = IntervalSeconds,
        Bindings = Bindings.Select(b => new ArpBinding
        {
            InterfaceIndex = b.InterfaceIndex,
            InterfaceName = b.InterfaceName,
            IpAddress = b.IpAddress,
            MacAddress = b.MacAddress,
            IsGateway = b.IsGateway,
            BoundAt = b.BoundAt,
        }).ToList(),
        Gateways = Gateways.Select(g => new ArpGatewayBaseline
        {
            InterfaceIndex = g.InterfaceIndex,
            GatewayIp = g.GatewayIp,
            MacAddress = g.MacAddress,
            LearnedAt = g.LearnedAt,
        }).ToList(),
    };
}

/// <summary>ARP 表中的一条邻居项（IPv4）。</summary>
public sealed class ArpNeighborInfo
{
    public int InterfaceIndex { get; init; }
    public string IpAddress { get; init; } = string.Empty;
    public string MacAddress { get; init; } = string.Empty;
    public bool IsStatic { get; init; }
}

/// <summary>一块启用 IPv4 的网络适配器。</summary>
public sealed class ArpAdapterInfo
{
    public int Index { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string MacAddress { get; init; } = string.Empty;
    public IReadOnlyList<string> Ipv4Addresses { get; init; } = [];
    public string? GatewayIp { get; init; }
    public string? GatewayMac { get; init; }

    [JsonIgnore]
    public string Display => string.IsNullOrWhiteSpace(Description) ? Name : $"{Name}（{Description}）";

    [JsonIgnore]
    public string GatewayDisplay => string.IsNullOrWhiteSpace(GatewayIp)
        ? "无默认网关"
        : string.IsNullOrWhiteSpace(GatewayMac)
            ? $"{GatewayIp} · MAC 未知"
            : $"{GatewayIp} · {GatewayMac}";
}

/// <summary>一条识别出的 ARP 威胁。</summary>
public sealed class ArpThreat
{
    public ArpThreatLevel Level { get; init; }
    public ArpThreatKind Kind { get; init; }
    public int InterfaceIndex { get; init; }
    public string InterfaceName { get; init; } = string.Empty;
    public string IpAddress { get; init; } = string.Empty;
    public string OldMac { get; init; } = string.Empty;
    public string NewMac { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public bool Repairable { get; init; }

    /// <summary>同一 MAC 多 IP 事件涉及的其余 IP，用于列表标记。</summary>
    public IReadOnlyList<string> RelatedIps { get; init; } = [];

    [JsonIgnore]
    public string Key => $"{Kind}|{InterfaceIndex}|{IpAddress}|{NewMac}";
}

/// <summary>事件日志中的一条记录（持久化到 events.json）。</summary>
public sealed class ArpEventItem
{
    public DateTime Time { get; set; }
    public ArpThreatLevel Level { get; set; }
    public string Kind { get; set; } = string.Empty;
    public string InterfaceName { get; set; } = string.Empty;
    public string IpAddress { get; set; } = string.Empty;
    public string OldMac { get; set; } = string.Empty;
    public string NewMac { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;

    /// <summary>处置结果，例如“已自动恢复静态绑定”。</summary>
    public string Resolution { get; set; } = string.Empty;

    [JsonIgnore]
    public string TimeText => Time.ToString("MM-dd HH:mm:ss");

    [JsonIgnore]
    public string LevelText => Level switch
    {
        ArpThreatLevel.Danger => "高危",
        ArpThreatLevel.Warning => "警告",
        _ => "提示",
    };

    [JsonIgnore]
    public string LevelKind => Level switch
    {
        ArpThreatLevel.Danger => "danger",
        ArpThreatLevel.Warning => "warning",
        _ => "info",
    };

    [JsonIgnore]
    public string MacChangeText => string.IsNullOrWhiteSpace(OldMac)
        ? (string.IsNullOrWhiteSpace(NewMac) ? "—" : NewMac)
        : string.IsNullOrWhiteSpace(NewMac) || OldMac == NewMac
            ? OldMac
            : $"{OldMac} → {NewMac}";
}

/// <summary>ARP 表一行（界面直接绑定）。</summary>
public sealed class ArpDeviceRow
{
    public int InterfaceIndex { get; init; }
    public string InterfaceName { get; init; } = string.Empty;
    public string IpAddress { get; init; } = string.Empty;
    public string MacAddress { get; init; } = string.Empty;
    public bool IsStatic { get; init; }
    public bool IsGateway { get; init; }
    public bool IsTrusted { get; init; }
    public bool IsPresent { get; init; } = true;
    public string StatusKind { get; init; } = "new";
    public string StatusText { get; init; } = string.Empty;
    public string Note { get; init; } = string.Empty;
    public DateTime LastSeen { get; init; } = DateTime.Now;

    [JsonIgnore]
    public string TypeText => IsPresent ? (IsStatic ? "静态" : "动态") : "—";

    [JsonIgnore]
    public string LastSeenText => IsPresent ? LastSeen.ToString("HH:mm:ss") : "—";

    [JsonIgnore]
    public bool CanBind => IsPresent && !IsTrusted;

    [JsonIgnore]
    public bool CanUnbind => IsTrusted;
}

/// <summary>一次刷新得到的界面快照。</summary>
public sealed class ArpGuardSnapshot
{
    public DateTime Timestamp { get; init; }
    public bool Monitoring { get; init; }
    public bool AutoStart { get; init; }
    public bool AutoRepair { get; init; }
    public bool Notify { get; init; }
    public int IntervalSeconds { get; init; }
    public bool IsElevated { get; init; }
    public bool Scanning { get; init; }
    public int ScanDone { get; init; }
    public int ScanTotal { get; init; }
    public string ProtectionKind { get; init; } = "idle";
    public string ProtectionText { get; init; } = string.Empty;
    public string Summary { get; init; } = string.Empty;
    public string GatewaySummary { get; init; } = string.Empty;
    public int DangerCount { get; init; }
    public int WarningCount { get; init; }
    public int TrustedCount { get; init; }
    public int PresentCount { get; init; }
    public string DataDirectory { get; init; } = string.Empty;
    public IReadOnlyList<ArpAdapterInfo> Adapters { get; init; } = [];
    public IReadOnlyList<ArpDeviceRow> Devices { get; init; } = [];
    public IReadOnlyList<ArpBinding> Bindings { get; init; } = [];
    public IReadOnlyList<ArpEventItem> Events { get; init; } = [];
}
