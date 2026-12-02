using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using DevEnv.Core.ArpGuard.Models;

namespace DevEnv.Core.ArpGuard.Services;

/// <summary>读取 ARP 表 / 适配器信息，并提供静态绑定、删除与 ARP 探测的薄封装。</summary>
public sealed class ArpTableReader
{
    /// <summary>读取当前 IPv4 ARP 表（只返回有 MAC 的条目）。</summary>
    public (IReadOnlyList<ArpNeighborInfo> Entries, string? Error) ReadTable() =>
        Native.ArpGuardNative.ReadTable();

    /// <summary>枚举已启用、具备 IPv4 地址的适配器（不含回环与隧道）。</summary>
    public IReadOnlyList<ArpAdapterInfo> GetAdapters()
    {
        var adapters = new List<ArpAdapterInfo>();
        NetworkInterface[] all;
        try
        {
            all = NetworkInterface.GetAllNetworkInterfaces();
        }
        catch
        {
            return adapters;
        }

        foreach (var ni in all)
        {
            try
            {
                if (ni.OperationalStatus != OperationalStatus.Up)
                    continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                    continue;

                var properties = ni.GetIPProperties();
                var ipv4 = properties.GetIPv4Properties();
                if (ipv4 is null)
                    continue;

                var addresses = properties.UnicastAddresses
                    .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                    .Select(a => a.Address)
                    .ToList();
                if (addresses.Count == 0)
                    continue;

                var gateway = properties.GatewayAddresses
                    .Select(g => g.Address)
                    .FirstOrDefault(a =>
                        a.AddressFamily == AddressFamily.InterNetwork
                        && !a.Equals(IPAddress.Any));

                adapters.Add(new ArpAdapterInfo
                {
                    Index = ipv4.Index,
                    Name = ni.Name,
                    Description = ni.Description,
                    MacAddress = FormatPhysical(ni.GetPhysicalAddress()),
                    Ipv4Addresses = addresses.Select(a => a.ToString()).ToList(),
                    GatewayIp = gateway?.ToString(),
                });
            }
            catch
            {
                // 适配器在枚举过程中被移除 / 驱动异常时跳过
            }
        }

        return adapters;
    }

    /// <summary>读取指定适配器的网关 MAC（先查 ARP 表，查不到再发一次 ARP 请求）。</summary>
    public string? ResolveGatewayMac(int interfaceIndex, string gatewayIp)
    {
        var (entries, _) = ReadTable();
        var cached = entries.FirstOrDefault(e =>
            e.InterfaceIndex == interfaceIndex && e.IpAddress == gatewayIp);
        if (cached is not null)
            return cached.MacAddress;

        return TryProbe(gatewayIp, out var mac) ? mac : null;
    }

    /// <summary>主动发送 ARP 请求解析 IP 的 MAC；局域网扫描也走这里。</summary>
    public bool TryProbe(string ipAddress, out string mac)
    {
        mac = string.Empty;
        if (!IPAddress.TryParse(ipAddress, out var ip))
            return false;
        if (Native.ArpGuardNative.TrySendArp(ip, out var resolved) is not null)
            return false;
        mac = resolved;
        return true;
    }

    /// <summary>把 IP→MAC 写成静态 ARP 条目；成功返回 null，失败返回原因。</summary>
    public string? ApplyStatic(int interfaceIndex, string ipAddress, string macAddress)
    {
        if (!IPAddress.TryParse(ipAddress, out var ip))
            return "IP 地址格式无效";
        return Native.ArpGuardNative.ApplyStaticEntry(interfaceIndex, ip, macAddress);
    }

    /// <summary>删除指定接口上的邻居项，让系统重新按动态 ARP 解析。</summary>
    public string? DeleteEntry(int interfaceIndex, string ipAddress)
    {
        if (!IPAddress.TryParse(ipAddress, out var ip))
            return "IP 地址格式无效";
        return Native.ArpGuardNative.DeleteEntry(interfaceIndex, ip);
    }

    /// <summary>MAC 是否为有效单播地址。</summary>
    public static bool IsUnicastMac(string mac) => Native.ArpGuardNative.IsUnicastMac(mac);

    private static string FormatPhysical(PhysicalAddress address)
    {
        var bytes = address.GetAddressBytes();
        return bytes.Length == 0
            ? string.Empty
            : string.Join('-', bytes.Select(b => b.ToString("X2")));
    }
}
