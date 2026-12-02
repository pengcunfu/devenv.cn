using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using DevEnv.Core.NetworkRepair.Models;

namespace DevEnv.Core.NetworkRepair.Services;

/// <summary>网络适配器快照与 DNS 读写。</summary>
public static class AdapterInspector
{
    /// <summary>常用的「公共 DNS / 运营商 DNS」判定集合（含 IPv6 公共解析）。</summary>
    private static readonly string[] KnownDnsPrefixes =
        ["223.5.", "223.6.", "119.29.", "180.76.", "114.114.", "8.8.", "1.1.", "2400:3200", "2402:4e00", "2606:4700"];

    /// <summary>读出所有物理 / 虚拟适配器（含已禁用的）。</summary>
    public static IReadOnlyList<AdapterView> GetAdapters()
    {
        var wmiAdapters = ReadWmiAdapters();
        var result = new List<AdapterView>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                continue;

            var isVirtual = adapter.NetworkInterfaceType is NetworkInterfaceType.Unknown;
            if (isVirtual && string.IsNullOrWhiteSpace(adapter.GetPhysicalAddress().ToString()))
                continue;

            // Windows 会为 WFP / 过滤驱动 / 虚拟适配器生成大量「本地连接* N」伪网卡，
            // 它们没有真实用途，列出来只会干扰诊断与修复
            if (!IsRealAdapter(adapter.Name, adapter.Description))
                continue;

            var props = SafeProperties(adapter);
            var addresses = new List<string>();
            var gateways = new List<string>();
            var dns = new List<string>();

            if (props is not null)
            {
                foreach (var address in props.UnicastAddresses)
                {
                    if (address.Address.AddressFamily == AddressFamily.InterNetwork)
                        addresses.Add(address.Address.ToString());
                }

                foreach (var gateway in props.GatewayAddresses)
                {
                    if (gateway.Address.AddressFamily == AddressFamily.InterNetwork
                        && !gateway.Address.Equals(IPAddress.Any)
                        && !gateway.Address.Equals(IPAddress.None))
                    {
                        gateways.Add(gateway.Address.ToString());
                    }
                }

                foreach (var server in props.DnsAddresses)
                {
                    if (server.AddressFamily == AddressFamily.InterNetwork
                        && !server.Equals(IPAddress.Any)
                        && !server.Equals(IPAddress.None))
                    {
                        dns.Add(server.ToString());
                    }
                }
            }

            var id = adapter.Id;
            seen.Add(id);
            wmiAdapters.TryGetValue(id, out var wmi);
            result.Add(new AdapterView
            {
                Id = id,
                Name = string.IsNullOrWhiteSpace(adapter.Name) ? wmi?.Name ?? id : adapter.Name,
                Description = adapter.Description,
                Enabled = true,
                MacAddress = FormatMac(adapter.GetPhysicalAddress()),
                StatusText = adapter.OperationalStatus switch
                {
                    OperationalStatus.Up => "已连接",
                    OperationalStatus.Down => "无连接",
                    OperationalStatus.Dormant => "休眠",
                    OperationalStatus.NotPresent => "设备不存在",
                    OperationalStatus.LowerLayerDown => "下层断开",
                    _ => adapter.OperationalStatus.ToString(),
                },
                Ipv4Text = string.Join(", ", addresses),
                GatewayText = string.Join(", ", gateways.Distinct()),
                DnsText = string.Join(", ", dns.Distinct()),
            });
        }

        // 已禁用的适配器在 .NET 里不会出现在 GetAllNetworkInterfaces，从 WMI 补
        foreach (var entry in wmiAdapters.Values)
        {
            if (seen.Contains(entry.Id) || entry.Enabled)
                continue;
            if (!IsRealAdapter(entry.Name, entry.Description))
                continue;

            result.Add(new AdapterView
            {
                Id = entry.Id,
                Name = entry.Name,
                Description = entry.Description,
                Enabled = false,
                MacAddress = entry.MacAddress,
                StatusText = "已禁用",
            });
        }

        return result
            .OrderBy(a => a.Enabled ? 0 : 1)
            .ThenBy(a => a.Name, StringComparer.CurrentCulture)
            .ToList();
    }

    /// <summary>当前生效的解析服务器（只统计启用的适配器，IPv4 优先）。</summary>
    public static IReadOnlyList<DnsServerView> GetActiveDnsServers()
    {
        var views = new List<DnsServerView>();
        foreach (var adapter in GetAdapters().Where(a => a.Enabled))
        {
            var servers = adapter.DnsText
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();
            if (servers.Count == 0)
                continue;

            views.Add(new DnsServerView
            {
                AdapterName = adapter.Name,
                Servers = servers,
                IsPublic = servers.All(IsKnownDns),
            });
        }

        return views;
    }

    /// <summary>常见公共 DNS 的推荐列表（界面「一键切换」用）。</summary>
    public static IReadOnlyList<(string Name, string Primary, string Secondary)> RecommendedDnsServers { get; } =
    [
        ("阿里 DNS", "223.5.5.5", "223.6.6.6"),
        ("腾讯 DNSPod", "119.29.29.29", "182.254.116.116"),
        ("百度 DNS", "180.76.76.76", "223.5.5.5"),
        ("114 DNS", "114.114.114.114", "114.114.115.115"),
        ("Cloudflare", "1.1.1.1", "1.0.0.1"),
        ("Google", "8.8.8.8", "8.8.4.4"),
    ];

    /// <summary>判断一个地址是否属于公共解析服务器（含运营商默认的常见段不算）。</summary>
    public static bool IsKnownDns(string server) =>
        KnownDnsPrefixes.Any(prefix => server.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    /// <summary>宿主网卡上的默认网关（取第一条有网关的启用适配器）。</summary>
    public static string? GetDefaultGateway() =>
        GetAdapters()
            .Where(a => a.Enabled && a.HasDefaultGateway)
            .Select(a => a.GatewayText.Split(',')[0].Trim())
            .FirstOrDefault();

    private static NetworkInterfaceProperties? SafeProperties(NetworkInterface adapter)
    {
        try
        {
            return new NetworkInterfaceProperties(adapter.GetIPProperties());
        }
        catch
        {
            return null;
        }
    }

    /// <summary>把 <see cref="IPInterfaceProperties"/> 包一层，避免个别适配器抛异常时整批失败。</summary>
    private sealed class NetworkInterfaceProperties
    {
        private readonly IPInterfaceProperties _properties;

        public NetworkInterfaceProperties(IPInterfaceProperties properties) => _properties = properties;

        public IEnumerable<UnicastIPAddressInformation> UnicastAddresses
        {
            get
            {
                try { return _properties.UnicastAddresses.ToList(); }
                catch { return []; }
            }
        }

        public IEnumerable<GatewayIPAddressInformation> GatewayAddresses
        {
            get
            {
                try { return _properties.GatewayAddresses.ToList(); }
                catch { return []; }
            }
        }

        public IEnumerable<IPAddress> DnsAddresses
        {
            get
            {
                try { return _properties.DnsAddresses.ToList(); }
                catch { return []; }
            }
        }
    }

    private static string FormatMac(PhysicalAddress address)
    {
        var bytes = address.GetAddressBytes();
        return bytes.Length == 0 ? string.Empty : string.Join("-", bytes.Select(b => b.ToString("X2")));
    }

    /// <summary>过滤 WFP / 过滤驱动 / 虚拟适配器等没有实际联网用途的伪网卡。</summary>
    private static bool IsRealAdapter(string name, string description)
    {
        // 「本地连接* 1」这类带星号的名字是 Windows 隐藏的伪网卡
        if (name.Contains('*'))
            return false;

        var text = name + " " + description;
        string[] excluded =
        [
            "WFP", "Filter", "Miniport", "LightWeight", "Virtual", "Wi-Fi Direct",
            "Kernel", "Loopback", "Teredo", "IP-HTTPS", "6to4", "ISATAP",
            "WAN Miniport", "Multiplexor", "Packet Scheduler", "QoS", "Bluetooth",
            "蓝牙", "虚拟", "Hyper-V", "VMware", "VirtualBox", "Npcap",
        ];
        return !excluded.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
    }

    private sealed record WmiAdapter(string Id, string Name, string Description, bool Enabled, string MacAddress);

    /// <summary>
    /// 从 WMI <c>Win32_NetworkAdapter</c> 读出适配器显示名与启用状态。
    /// 已禁用的网卡不会出现在 <see cref="NetworkInterface.GetAllNetworkInterfaces"/>，只能从这里拿；
    /// 这里只负责展示与定位，启用 / 禁用动作走 PowerShell / netsh。
    /// </summary>
    private static Dictionary<string, WmiAdapter> ReadWmiAdapters()
    {
        var map = new Dictionary<string, WmiAdapter>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var searcher = new System.Management.ManagementObjectSearcher(
                "SELECT GUID, Name, NetConnectionID, NetEnabled, MACAddress, PNPDeviceID FROM Win32_NetworkAdapter " +
                "WHERE GUID IS NOT NULL AND NetConnectionID IS NOT NULL");
            using var collection = searcher.Get();
            foreach (System.Management.ManagementObject item in collection)
            {
                using (item)
                {
                    var guid = item["GUID"] as string;
                    if (string.IsNullOrWhiteSpace(guid))
                        continue;

                    // WMI 的 GUID 带花括号，与 NetworkInterface.Id 一致
                    var name = item["NetConnectionID"] as string ?? guid;
                    var description = item["Name"] as string ?? name;
                    var enabled = item["NetEnabled"] is not bool flag || flag;
                    var mac = item["MACAddress"] as string ?? string.Empty;
                    map[guid] = new WmiAdapter(guid, name, description, enabled, mac);
                }
            }
        }
        catch
        {
            // WMI 不可用时只返回 .NET 能看到的适配器
        }

        return map;
    }
}