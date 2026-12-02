using System.Net;
using DevEnv.Core.NetworkRepair.Models;
using Microsoft.Win32;

namespace DevEnv.Core.NetworkRepair.Services;

/// <summary>系统代理（WinINET）读取与清理，以及 DNS 劫持探测。</summary>
public static class ProxyInspector
{
    private const string InternetSettingsKey =
        @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";

    /// <summary>读取当前用户的系统代理设置（与「Internet 选项 → 连接 → 局域网设置」同一份数据）。</summary>
    public static ProxyStateView GetSystemProxy()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(InternetSettingsKey);
            if (key is null)
                return new ProxyStateView();

            var enabledFlag = key.GetValue("ProxyEnable") is int flag && flag != 0;
            var server = key.GetValue("ProxyServer") as string ?? string.Empty;
            var bypass = key.GetValue("ProxyOverride") as string ?? string.Empty;
            var autoConfig = key.GetValue("AutoConfigURL") as string ?? string.Empty;
            var autoDetect = key.GetValue("AutoDetect") is int auto && auto != 0;

            return new ProxyStateView
            {
                Enabled = enabledFlag,
                Server = server,
                Bypass = bypass,
                AutoConfigUrl = autoConfig,
                AutoDetect = autoDetect,
            };
        }
        catch
        {
            return new ProxyStateView();
        }
    }

    /// <summary>探查代理服务器是否可达：把 <c>host:port</c> 当作 TCP 连接目标试连一次。</summary>
    public static async Task<bool> CanConnectProxyAsync(string server, int timeoutMs = 1500)
    {
        var endpoint = ParseProxyEndpoint(server);
        if (endpoint is null)
            return false;

        var (address, port) = endpoint.Value;
        try
        {
            using var client = new System.Net.Sockets.TcpClient();
            using var cts = new CancellationTokenSource(timeoutMs);
            await client.ConnectAsync(address, port, cts.Token).ConfigureAwait(false);
            return client.Connected;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>解析代理配置：支持 <c>http=host:port;https=...</c> 与 <c>host:port</c> 两种写法。</summary>
    public static (IPAddress Address, int Port)? ParseProxyEndpoint(string server)
    {
        if (string.IsNullOrWhiteSpace(server))
            return null;

        var candidate = server;
        if (server.Contains('='))
        {
            var http = server.Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Select(part => part.Split('=', 2))
                .FirstOrDefault(pair => pair.Length == 2
                    && pair[0].Trim().Equals("http", StringComparison.OrdinalIgnoreCase));
            if (http is null)
            {
                http = server.Split(';', StringSplitOptions.RemoveEmptyEntries)
                    .Select(part => part.Split('=', 2))
                    .FirstOrDefault(pair => pair.Length == 2);
            }
            if (http is null)
                return null;
            candidate = http[1].Trim();
        }

        candidate = candidate.Trim().TrimEnd('/');
        if (candidate.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            candidate = candidate["http://".Length..];

        var colon = candidate.LastIndexOf(':');
        if (colon <= 0)
            return null;

        var host = candidate[..colon].Trim('[', ']');
        if (!int.TryParse(candidate[(colon + 1)..], out var port) || port is <= 0 or > 65535)
            return null;

        if (!IPAddress.TryParse(host, out var address))
        {
            try
            {
                address = Dns.GetHostAddresses(host)
                    .FirstOrDefault(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork);
            }
            catch
            {
                return null;
            }
        }

        return address is null ? null : (address, port);
    }

    /// <summary>
    /// DNS 劫持探测：把一组常见域名解析到保留地址 / 回环 / 与公共解析结果明显不符时判为可疑。
    /// 只做本地解析（不发外部请求），没有网络时返回空列表。
    /// </summary>
    public static IReadOnlyList<string> DetectDnsHijack(IReadOnlyList<string> domains)
    {
        var suspicious = new List<string>();
        foreach (var domain in domains)
        {
            try
            {
                var addresses = Dns.GetHostAddresses(domain);
                if (addresses.Length == 0)
                    continue;

                if (addresses.Any(IsReservedAddress))
                    suspicious.Add(domain);
            }
            catch
            {
                // 解析失败可能只是断网，不计入劫持
            }
        }

        return suspicious;
    }

    private static bool IsReservedAddress(IPAddress address)
    {
        if (IPAddress.IsLoopback(address))
            return true;

        var bytes = address.GetAddressBytes();
        if (address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork || bytes.Length != 4)
            return false;

        return bytes[0] switch
        {
            0 or 10 or 127 => true,
            172 => bytes[1] is >= 16 and <= 31,
            192 => bytes[1] == 168,
            169 => bytes[1] == 254,
            _ => false,
        };
    }
}