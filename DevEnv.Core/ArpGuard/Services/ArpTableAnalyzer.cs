using System.Net;
using DevEnv.Core.ArpGuard.Models;

namespace DevEnv.Core.ArpGuard.Services;

/// <summary>
/// ARP 表分析（纯逻辑，不碰系统 API）：
/// 把当前邻居表、网关基线、静态绑定放在一起比对，产出可展示的威胁列表。
/// </summary>
public static class ArpTableAnalyzer
{
    public static IReadOnlyList<ArpThreat> Analyze(
        IReadOnlyList<ArpNeighborInfo> neighbors,
        IReadOnlyList<ArpAdapterInfo> adapters,
        IReadOnlyList<ArpBinding> bindings,
        IReadOnlyList<ArpGatewayBaseline> gateways)
    {
        var threats = new List<ArpThreat>();

        // 解析未完成（MAC 全零）的条目不算有效邻居，否则绑定 / 网关检查会误报
        var usable = neighbors.Where(n => HasUsableMac(n.MacAddress)).ToList();

        var lookup = new Dictionary<string, ArpNeighborInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var neighbor in usable)
        {
            var key = NeighborKey(neighbor.InterfaceIndex, neighbor.IpAddress);
            lookup[key] = neighbor;
        }

        var adapterByIndex = adapters.ToDictionary(a => a.Index);
        var bindingsByKey = bindings
            .GroupBy(b => b.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var baselinesByKey = gateways
            .GroupBy(g => ArpGatewayBaseline.BaselineKey(g.InterfaceIndex, g.GatewayIp),
                StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        // 1. 静态绑定校验：MAC 变了、退回动态、或者设备消失
        foreach (var binding in bindings)
        {
            var interfaceName = ResolveName(adapterByIndex, binding.InterfaceIndex, binding.InterfaceName);
            lookup.TryGetValue(NeighborKey(binding.InterfaceIndex, binding.IpAddress), out var neighbor);

            if (neighbor is null)
            {
                threats.Add(new ArpThreat
                {
                    Level = ArpThreatLevel.Info,
                    Kind = ArpThreatKind.BindingMissing,
                    InterfaceIndex = binding.InterfaceIndex,
                    InterfaceName = interfaceName,
                    IpAddress = binding.IpAddress,
                    OldMac = binding.MacAddress,
                    Message = $"绑定的地址 {binding.IpAddress} 当前不在 ARP 表中（设备离线或被系统清除）",
                });
                continue;
            }

            if (!MacEquals(neighbor.MacAddress, binding.MacAddress))
            {
                threats.Add(new ArpThreat
                {
                    Level = ArpThreatLevel.Danger,
                    Kind = ArpThreatKind.BindingMacChanged,
                    InterfaceIndex = binding.InterfaceIndex,
                    InterfaceName = interfaceName,
                    IpAddress = binding.IpAddress,
                    OldMac = binding.MacAddress,
                    NewMac = neighbor.MacAddress,
                    Message = $"已绑定的地址 {binding.IpAddress} 的 MAC 从 {binding.MacAddress} 变为 {neighbor.MacAddress}，疑似 ARP 欺骗",
                    Repairable = true,
                });
            }
            else if (!neighbor.IsStatic)
            {
                threats.Add(new ArpThreat
                {
                    Level = ArpThreatLevel.Warning,
                    Kind = ArpThreatKind.BindingNotStatic,
                    InterfaceIndex = binding.InterfaceIndex,
                    InterfaceName = interfaceName,
                    IpAddress = binding.IpAddress,
                    OldMac = binding.MacAddress,
                    NewMac = neighbor.MacAddress,
                    Message = $"地址 {binding.IpAddress} 的静态绑定被系统改回了动态条目",
                    Repairable = true,
                });
            }
        }

        // 2. 网关基线校验：网关 MAC 变化是中间人攻击最直接的信号
        foreach (var adapter in adapters)
        {
            if (string.IsNullOrWhiteSpace(adapter.GatewayIp))
                continue;
            if (bindingsByKey.ContainsKey(ArpBinding.BindingKey(adapter.Index, adapter.GatewayIp)))
                continue; // 已显式绑定，第 1 步已经检查

            lookup.TryGetValue(NeighborKey(adapter.Index, adapter.GatewayIp), out var neighbor);

            if (neighbor is not null && !Native.ArpGuardNative.IsUnicastMac(neighbor.MacAddress))
            {
                threats.Add(new ArpThreat
                {
                    Level = ArpThreatLevel.Danger,
                    Kind = ArpThreatKind.InvalidMac,
                    InterfaceIndex = adapter.Index,
                    InterfaceName = adapter.Name,
                    IpAddress = adapter.GatewayIp,
                    NewMac = neighbor.MacAddress,
                    Message = $"网关 {adapter.GatewayIp} 的 MAC 是组播 / 广播 / 空地址（{neighbor.MacAddress}），ARP 表异常",
                });
                continue;
            }

            if (!baselinesByKey.TryGetValue(
                    ArpGatewayBaseline.BaselineKey(adapter.Index, adapter.GatewayIp), out var baseline))
                continue;

            if (neighbor is null)
            {
                threats.Add(new ArpThreat
                {
                    Level = ArpThreatLevel.Warning,
                    Kind = ArpThreatKind.GatewayMissing,
                    InterfaceIndex = adapter.Index,
                    InterfaceName = adapter.Name,
                    IpAddress = adapter.GatewayIp,
                    OldMac = baseline.MacAddress,
                    Message = $"网关 {adapter.GatewayIp} 当前不在 ARP 表中，可能已被清除或网络已断开",
                });
            }
            else if (!MacEquals(neighbor.MacAddress, baseline.MacAddress))
            {
                threats.Add(new ArpThreat
                {
                    Level = ArpThreatLevel.Danger,
                    Kind = ArpThreatKind.GatewayMacChanged,
                    InterfaceIndex = adapter.Index,
                    InterfaceName = adapter.Name,
                    IpAddress = adapter.GatewayIp,
                    OldMac = baseline.MacAddress,
                    NewMac = neighbor.MacAddress,
                    Message = $"网关 {adapter.GatewayIp} 的 MAC 从 {baseline.MacAddress} 变为 {neighbor.MacAddress}，疑似 ARP 欺骗",
                    Repairable = true,
                });
            }
        }

        // 3. 同一 MAC 对应多个 IP：代理 ARP / 欺骗的常见特征
        var sharedGroups = usable
            .Where(n => IsRoutableIp(n.IpAddress) && Native.ArpGuardNative.IsUnicastMac(n.MacAddress))
            .GroupBy(n => (n.InterfaceIndex, Mac: NormalizeMac(n.MacAddress)))
            .Where(g => g.Select(n => n.IpAddress).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1);

        foreach (var group in sharedGroups)
        {
            var ips = group
                .Select(n => n.IpAddress)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var interfaceIndex = group.Key.InterfaceIndex;
            var interfaceName = ResolveName(adapterByIndex, interfaceIndex, null);
            var gatewayInvolved = adapterByIndex.TryGetValue(interfaceIndex, out var adapter)
                && !string.IsNullOrWhiteSpace(adapter.GatewayIp)
                && ips.Contains(adapter.GatewayIp, StringComparer.OrdinalIgnoreCase);
            var trustedInvolved = ips.Any(ip =>
                bindingsByKey.ContainsKey(ArpBinding.BindingKey(interfaceIndex, ip)));

            threats.Add(new ArpThreat
            {
                Level = gatewayInvolved || trustedInvolved ? ArpThreatLevel.Danger : ArpThreatLevel.Warning,
                Kind = ArpThreatKind.SharedMac,
                InterfaceIndex = interfaceIndex,
                InterfaceName = interfaceName,
                IpAddress = ips[0],
                NewMac = group.First().MacAddress,
                Message = $"同一 MAC（{group.First().MacAddress}）同时对应 {ips.Count} 个 IP：{string.Join("、", ips)}，常见于 ARP 欺骗或代理 ARP",
                RelatedIps = ips,
            });
        }

        return threats
            .OrderByDescending(t => t.Level)
            .ThenBy(t => t.InterfaceIndex)
            .ThenBy(t => t.IpAddress, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>统一 MAC 写法（去掉分隔符并转大写），用于比较。</summary>
    public static string NormalizeMac(string mac) =>
        string.IsNullOrWhiteSpace(mac)
            ? string.Empty
            : new string(mac.Where(Uri.IsHexDigit).ToArray()).ToUpperInvariant();

    public static bool MacEquals(string left, string right) =>
        NormalizeMac(left) == NormalizeMac(right);

    /// <summary>有实际内容、可参与比对的 MAC（排除空值 / 全零）。</summary>
    private static bool HasUsableMac(string mac)
    {
        var normalized = NormalizeMac(mac);
        return normalized.Length > 0 && normalized.Any(c => c != '0');
    }

    private static string NeighborKey(int interfaceIndex, string ipAddress) =>
        $"{interfaceIndex}|{ipAddress}";

    private static string ResolveName(
        IReadOnlyDictionary<int, ArpAdapterInfo> adapters,
        int interfaceIndex,
        string? fallback) =>
        adapters.TryGetValue(interfaceIndex, out var adapter)
            ? adapter.Name
            : string.IsNullOrWhiteSpace(fallback) ? $"接口 {interfaceIndex}" : fallback;

    private static bool IsRoutableIp(string text)
    {
        if (!IPAddress.TryParse(text, out var ip)
            || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            return false;

        var bytes = ip.GetAddressBytes();
        if (bytes[0] == 0 || bytes[0] == 127 || bytes[0] >= 224)
            return false;
        return true;
    }
}
