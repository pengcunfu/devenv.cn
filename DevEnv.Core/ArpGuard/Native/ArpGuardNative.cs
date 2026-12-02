using System.ComponentModel;
using System.Net;
using System.Runtime.InteropServices;
using DevEnv.Core.ArpGuard.Models;

namespace DevEnv.Core.ArpGuard.Native;

/// <summary>
/// IPv4 ARP 表相关的 IP Helper API（iphlpapi.dll）。
/// 读取用 <see cref="GetIpNetTable"/>，写入 / 删除用 <see cref="CreateIpNetEntry"/> /
/// <see cref="SetIpNetEntry"/> / <see cref="DeleteIpNetEntry"/>；写入需要管理员权限。
/// </summary>
internal static class ArpGuardNative
{
    public const uint NoError = 0;
    public const uint ErrorInsufficientBuffer = 122;
    public const uint ErrorNotFound = 1168;
    public const uint ErrorObjectAlreadyExists = 5010;

    /// <summary>MIB_IPNET_TYPE_OTHER。</summary>
    public const uint TypeOther = 1;
    /// <summary>MIB_IPNET_TYPE_INVALID。</summary>
    public const uint TypeInvalid = 2;
    /// <summary>MIB_IPNET_TYPE_DYNAMIC。</summary>
    public const uint TypeDynamic = 3;
    /// <summary>MIB_IPNET_TYPE_STATIC。</summary>
    public const uint TypeStatic = 4;

    /// <summary>MIB_IPNETROW（IPv4，MAXLEN_PHYSADDR = 8）。</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct MibIpNetRow
    {
        public uint Index;
        public uint PhysAddrLen;

        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public byte[] PhysAddr;

        /// <summary>IPv4 地址，按内存中的网络字节序保存。</summary>
        public uint Address;

        public uint Type;
    }

    [DllImport("iphlpapi.dll", SetLastError = true)]
    public static extern uint GetIpNetTable(
        IntPtr pIpNetTable,
        ref int pdwSize,
        [MarshalAs(UnmanagedType.Bool)] bool bOrder);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    public static extern uint CreateIpNetEntry(ref MibIpNetRow pArpEntry);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    public static extern uint SetIpNetEntry(ref MibIpNetRow pArpEntry);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    public static extern uint DeleteIpNetEntry(ref MibIpNetRow pArpEntry);

    [DllImport("iphlpapi.dll", ExactSpelling = true)]
    private static extern uint SendARP(uint destIp, uint srcIp, byte[] macAddr, ref int phyAddrLen);

    /// <summary>读取整张 IPv4 ARP 表。</summary>
    public static (IReadOnlyList<ArpNeighborInfo> Entries, string? Error) ReadTable()
    {
        var size = 0;
        var result = GetIpNetTable(IntPtr.Zero, ref size, false);
        if (result != ErrorInsufficientBuffer && result != NoError)
            return ([], DescribeError(result));

        if (size <= 0)
            return ([], null);

        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            result = GetIpNetTable(buffer, ref size, false);
            if (result != NoError)
                return ([], DescribeError(result));

            var count = Marshal.ReadInt32(buffer);
            var offset = Marshal.SizeOf<uint>();
            var rowSize = Marshal.SizeOf<MibIpNetRow>();
            var entries = new List<ArpNeighborInfo>(Math.Max(count, 0));

            for (var i = 0; i < count; i++)
            {
                var row = Marshal.PtrToStructure<MibIpNetRow>(buffer + offset + i * rowSize);
                var length = (int)Math.Min(row.PhysAddrLen, (uint)row.PhysAddr.Length);
                if (length <= 0)
                    continue;

                var mac = FormatMac(row.PhysAddr, length);
                var ip = new IPAddress(ToNetworkBytes(row.Address)).ToString();
                entries.Add(new ArpNeighborInfo
                {
                    InterfaceIndex = (int)row.Index,
                    IpAddress = ip,
                    MacAddress = mac,
                    IsStatic = row.Type == TypeStatic,
                });
            }

            return (entries, null);
        }
        catch (Exception ex)
        {
            return ([], ex.Message);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>把 IPv4 地址与 MAC 写成静态邻居项。</summary>
    public static string? ApplyStaticEntry(int interfaceIndex, IPAddress ip, string macText)
    {
        if (!TryParseMac(macText, out var mac, out var length))
            return "MAC 地址格式无效";

        var row = CreateRow(interfaceIndex, ip, mac, length, TypeStatic);

        // 已存在时 CreateIpNetEntry 返回 ERROR_OBJECT_ALREADY_EXISTS，改用 SetIpNetEntry 覆盖。
        var result = CreateIpNetEntry(ref row);
        if (result == ErrorObjectAlreadyExists)
            result = SetIpNetEntry(ref row);

        return result == NoError ? null : DescribeError(result);
    }

    /// <summary>删除指定接口上的邻居项（静态 / 动态都可以）。</summary>
    public static string? DeleteEntry(int interfaceIndex, IPAddress ip)
    {
        var row = CreateRow(interfaceIndex, ip, new byte[8], 0, TypeDynamic);
        var result = DeleteIpNetEntry(ref row);
        return result == NoError || result == ErrorNotFound ? null : DescribeError(result);
    }

    /// <summary>主动发送 ARP 请求解析目标 MAC；用于网关探测与局域网扫描。</summary>
    public static string? TrySendArp(IPAddress ip, out string mac)
    {
        mac = string.Empty;
        if (ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            return "仅支持 IPv4";

        var buffer = new byte[8];
        var length = 6;
        var result = SendARP(ToAddressValue(ip), 0, buffer, ref length);
        if (result != NoError)
            return DescribeError(result);

        mac = FormatMac(buffer, Math.Min(length, buffer.Length));
        return null;
    }

    /// <summary>判断 ARP 表项 MAC 是否是有效单播 MAC。</summary>
    public static bool IsUnicastMac(string mac)
    {
        if (!TryParseMac(mac, out var bytes, out var length) || length != 6)
            return false;
        if ((bytes[0] & 0x01) != 0)
            return false;
        return bytes[0] != 0 || bytes[1] != 0 || bytes[2] != 0
               || bytes[3] != 0 || bytes[4] != 0 || bytes[5] != 0;
    }

    public static bool TryParseMac(string text, out byte[] bytes, out int length)
    {
        bytes = new byte[8];
        length = 0;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var parts = text.Split(['-', ':', '.'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 6 || parts.Any(p => p.Length != 2))
            return false;

        for (var i = 0; i < 6; i++)
        {
            if (!byte.TryParse(parts[i], System.Globalization.NumberStyles.HexNumber, null, out var value))
                return false;
            bytes[i] = value;
        }

        length = 6;
        return true;
    }

    public static string FormatMac(IReadOnlyList<byte> bytes, int length)
    {
        if (length <= 0)
            return string.Empty;
        var safeLength = Math.Min(length, bytes.Count);
        return string.Join('-', Enumerable.Range(0, safeLength).Select(i => bytes[i].ToString("X2")));
    }

    private static MibIpNetRow CreateRow(
        int interfaceIndex,
        IPAddress ip,
        byte[] mac,
        int length,
        uint type)
    {
        var physAddr = new byte[8];
        Array.Copy(mac, physAddr, Math.Min(mac.Length, physAddr.Length));
        return new MibIpNetRow
        {
            Index = (uint)interfaceIndex,
            PhysAddrLen = (uint)length,
            PhysAddr = physAddr,
            Address = ToAddressValue(ip),
            Type = type,
        };
    }

    /// <summary>IP 字节序的 4 个字节按原样放入 uint，写回内存后仍是网络字节序。</summary>
    private static uint ToAddressValue(IPAddress ip) =>
        BitConverter.ToUInt32(ip.GetAddressBytes(), 0);

    /// <summary>从 uint 取回网络字节序的 4 个字节，再构造 IPAddress。</summary>
    private static byte[] ToNetworkBytes(uint value) => BitConverter.GetBytes(value);

    private static string DescribeError(uint code) =>
        $"错误码 {code}：{new Win32Exception((int)code).Message}";
}
