using System.IO;
using System.Text;
using DevEnv.Core.NetworkRepair.Models;

namespace DevEnv.Core.NetworkRepair.Services;

/// <summary>Hosts 文件检查与清理（清理前自动备份到网络修复历史目录）。</summary>
public static class HostsInspector
{
    /// <summary>常见被恶意 Hosts 改写来「断网 / 劫持」的域名关键词。</summary>
    private static readonly string[] SensitiveDomains =
    [
        "microsoft.com", "windowsupdate.com", "windows.com", "live.com", "office.com",
        "bing.com", "msn.com", "apple.com", "google.com", "cloudflare.com",
        "github.com", "qq.com", "baidu.com", "taobao.com", "alipay.com", "weixin.qq.com",
    ];

    /// <summary>本机域名，不算「被改写」。partner.microsoft.com 之类留给敏感域名判断。</summary>
    private static readonly HashSet<string> LoopbackNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "localhost", "localhost.localdomain", "local", "broadcasthost", "ip6-localhost",
        "ip6-loopback", "ip6-localnet", "ip6-mcastprefix", "ip6-allnodes", "ip6-allrouters",
        "ip6-allhosts",
    };

    public static string HostsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.System),
        "drivers", "etc", "hosts");

    /// <summary>解析 hosts 里的有效条目：<c>地址 域名 [域名...]</c>，忽略注释与空行。</summary>
    public static IReadOnlyList<HostsEntry> ParseEntries(string text)
    {
        var entries = new List<HostsEntry>();
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var commentIndex = line.IndexOf('#');
            var body = (commentIndex >= 0 ? line[..commentIndex] : line).Trim();
            if (body.Length == 0)
                continue;

            var parts = body.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2
                || !System.Net.IPAddress.TryParse(parts[0], out var address))
            {
                continue;
            }

            entries.Add(new HostsEntry
            {
                LineNumber = i + 1,
                Address = address,
                Hosts = parts.Skip(1).ToList(),
            });
        }

        return entries;
    }

    /// <summary>统计被改写的条目与可疑条目（敏感域名指向非公网地址）。</summary>
    public static HostsStateView GetState(string? lastBackupPath = null)
    {
        string text;
        try
        {
            text = File.Exists(HostsPath)
                ? File.ReadAllText(HostsPath, Encoding.UTF8)
                : string.Empty;
        }
        catch
        {
            text = string.Empty;
        }

        var entries = ParseEntries(text)
            .Where(e => e.Hosts.Any(h => !LoopbackNames.Contains(h)))
            .ToList();

        var suspicious = entries.Count(e => e.IsSuspicious);
        var summary = entries.Count == 0
            ? "Hosts 没有改写条目，解析全部走 DNS"
            : suspicious > 0
                ? $"{entries.Count} 个改写条目，其中 {suspicious} 个指向敏感域名"
                : $"{entries.Count} 个改写条目（未命中敏感域名）";

        return new HostsStateView
        {
            Path = HostsPath,
            EntryCount = entries.Count,
            SuspiciousCount = suspicious,
            Summary = summary,
            LastBackupPath = lastBackupPath ?? string.Empty,
        };
    }

    /// <summary>
    /// 清理 hosts：保留注释、空行、本机域名与所有不是敏感域名的条目。
    /// 返回 (是否改动, 写入前的备份路径)。写失败抛异常，由调用方转成失败结果。
    /// </summary>
    public static (bool Changed, string BackupPath) Clean(bool backup)
    {
        var original = File.Exists(HostsPath)
            ? File.ReadAllText(HostsPath, Encoding.UTF8)
            : string.Empty;

        var entries = ParseEntries(original);
        var keepLines = new HashSet<int>(entries
            .Where(e => !e.IsSuspicious)
            .Select(e => e.LineNumber));

        var sensitiveLineNumbers = entries
            .Where(e => e.IsSuspicious)
            .Select(e => e.LineNumber)
            .ToHashSet();
        if (sensitiveLineNumbers.Count == 0)
            return (false, string.Empty);

        var lines = original.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var kept = new List<string>(lines.Length);
        for (var i = 0; i < lines.Length; i++)
        {
            var lineNumber = i + 1;
            if (sensitiveLineNumbers.Contains(lineNumber))
                continue;
            kept.Add(lines[i]);
        }

        var backupPath = string.Empty;
        if (backup)
            backupPath = Backup(original);

        File.WriteAllText(HostsPath, string.Join(Environment.NewLine, kept), new UTF8Encoding(false));
        return (true, backupPath);
    }

    /// <summary>把当前 hosts 内容写到 <paramref name="directory"/> 下带时间戳的文件。</summary>
    public static string Backup(string content, string? directory = null)
    {
        directory ??= NetworkRepairHistoryStore.HostsBackupDirectory;
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"hosts-{DateTime.Now:yyyyMMdd-HHmmss}.bak");
        File.WriteAllText(path, content, new UTF8Encoding(false));
        return path;
    }

    /// <summary>hosts 单条改写记录。</summary>
    public sealed class HostsEntry
    {
        public int LineNumber { get; init; }
        public required System.Net.IPAddress Address { get; init; }
        public required IReadOnlyList<string> Hosts { get; init; }

        /// <summary>指向敏感域名且地址不是常规公网地址，视为可疑改写。</summary>
        public bool IsSuspicious =>
            Hosts.Any(host => SensitiveDomains.Any(domain =>
                host.Equals(domain, StringComparison.OrdinalIgnoreCase)
                || host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase)))
            && IsNonPublicAddress(Address);

        private static bool IsNonPublicAddress(System.Net.IPAddress address)
        {
            if (System.Net.IPAddress.IsLoopback(address))
                return true;

            if (address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
                return false;

            var bytes = address.GetAddressBytes();
            return bytes[0] switch
            {
                0 or 10 or 127 => true,
                172 => bytes[1] is >= 16 and <= 31,
                192 => bytes[1] == 168,
                169 => bytes[1] == 254,
                100 => bytes[1] is >= 64 and <= 127,
                _ => false,
            };
        }
    }
}