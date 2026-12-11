using System.Diagnostics;
using System.Globalization;
using System.Security.Principal;
using System.Text;
using DevEnv.Core.Wifi.Models;

namespace DevEnv.Core.Wifi.Services;

/// <summary>
/// WiFi 密码查看器的 C# 实现：调用 netsh 枚举本机保存的配置文件并读取明文密码。
/// 兼容中英文 Windows 的 netsh 输出，控制台字节优先按 UTF-8、再按 OEM / ANSI 解码。
/// </summary>
public static class WifiPasswordService
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly TimeSpan NetshTimeout = TimeSpan.FromSeconds(20);

    static WifiPasswordService()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public static bool IsElevated()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public static async Task<WifiScanResult> ScanAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            string currentSsid = await GetCurrentSsidAsync(cancellationToken).ConfigureAwait(false);
            string output = await RunNetshAsync(cancellationToken, "wlan", "show", "profiles")
                .ConfigureAwait(false);

            var names = new List<string>();
            foreach (string raw in SplitLines(output))
            {
                string line = raw.TrimStart();
                if (!LineHasKey(line, "All User Profile", "所有用户配置文件"))
                    continue;
                string? value = ValueAfterColon(line)?.Trim();
                if (!string.IsNullOrWhiteSpace(value) && !names.Contains(value))
                    names.Add(value);
            }

            var profiles = new List<WifiProfileInfo>(names.Count);
            int index = 1;
            foreach (string name in names)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ProfileDetail detail = await ParseProfileDetailAsync(name, cancellationToken)
                    .ConfigureAwait(false);
                profiles.Add(new WifiProfileInfo
                {
                    Index = index++,
                    Name = name,
                    Password = detail.Password,
                    IsCurrent = !string.IsNullOrEmpty(currentSsid)
                        && (name == currentSsid || name.Contains(currentSsid, StringComparison.Ordinal)),
                    NeedsAdmin = detail.NeedsAdmin,
                    IsOpen = detail.IsOpen,
                });
            }

            return new WifiScanResult(true, "", profiles, IsElevated());
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new WifiScanResult(false, ex.Message, [], IsElevated());
        }
    }

    private static async Task<string> GetCurrentSsidAsync(CancellationToken cancellationToken)
    {
        try
        {
            string output = await RunNetshAsync(cancellationToken, "wlan", "show", "interfaces")
                .ConfigureAwait(false);
            bool connected = false;
            string ssid = "";
            foreach (string raw in SplitLines(output))
            {
                string line = raw.TrimStart();
                if (LineHasKey(line, "State", "状态"))
                {
                    string? value = ValueAfterColon(line);
                    if (value is "connected" or "已连接")
                        connected = true;
                }
                else if (line.StartsWith("SSID", StringComparison.OrdinalIgnoreCase))
                {
                    string? value = ValueAfterColon(line);
                    if (!string.IsNullOrWhiteSpace(value))
                        ssid = value;
                }
            }
            return connected ? ssid : "";
        }
        catch
        {
            return "";
        }
    }

    private static async Task<ProfileDetail> ParseProfileDetailAsync(
        string name, CancellationToken cancellationToken)
    {
        var detail = new ProfileDetail();
        string output;
        try
        {
            output = await RunNetshAsync(
                cancellationToken, "wlan", "show", "profile", "name=" + name, "key=clear")
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            string message = ex.Message;
            if (ContainsAny(message, "denied", "拒绝", "权限"))
            {
                detail.NeedsAdmin = true;
                detail.Password = "需要管理员权限";
            }
            else
            {
                detail.Password = "无法获取";
            }
            return detail;
        }

        if (ContainsAny(output, "Access is denied", "访问被拒绝", "需要管理员权限"))
        {
            detail.NeedsAdmin = true;
            detail.Password = "需要管理员权限";
            return detail;
        }

        foreach (string raw in SplitLines(output))
        {
            string line = raw.TrimStart();
            if (LineHasKey(line, "Key Content", "关键内容"))
            {
                string? value = ValueAfterColon(line)?.Trim();
                if (string.IsNullOrEmpty(value))
                    continue;
                if (IsAbsentOrOpen(value))
                    detail.IsOpen = true;
                else
                    detail.Password = value;
            }
            else if (LineHasKey(line, "Security key", "安全密钥"))
            {
                string? value = ValueAfterColon(line)?.Trim();
                if (value is not null && IsAbsentOrOpen(value))
                    detail.IsOpen = true;
            }
            else if (LineHasKey(line, "Authentication", "身份验证"))
            {
                string? value = ValueAfterColon(line);
                if (value is not null
                    && (value.Contains("Open", StringComparison.OrdinalIgnoreCase)
                        || value.Contains("开放", StringComparison.Ordinal)))
                    detail.IsOpen = true;
            }
        }

        if (string.IsNullOrEmpty(detail.Password))
            detail.Password = detail.IsOpen ? "开放网络（无密码）" : "无法获取密码";
        return detail;
    }

    private static async Task<string> RunNetshAsync(
        CancellationToken cancellationToken, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "netsh.exe"),
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (string argument in arguments)
            startInfo.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = startInfo };
        if (!process.Start())
            throw new InvalidOperationException("无法启动 netsh");

        using var stdout = new MemoryStream();
        using var stderr = new MemoryStream();
        Task copyOutput = process.StandardOutput.BaseStream.CopyToAsync(stdout, cancellationToken);
        Task copyError = process.StandardError.BaseStream.CopyToAsync(stderr, cancellationToken);

        try
        {
            await Task.WhenAll(copyOutput, copyError)
                .WaitAsync(NetshTimeout, cancellationToken)
                .ConfigureAwait(false);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            try { process.Kill(entireProcessTree: true); } catch { /* ignore */ }
            throw new TimeoutException("netsh 执行超时");
        }

        string output = DecodeConsoleBytes(stdout.ToArray());
        string error = DecodeConsoleBytes(stderr.ToArray());
        if (process.ExitCode != 0)
        {
            string detail = string.IsNullOrWhiteSpace(error) ? output : error;
            if (detail.Length > 300)
                detail = detail[..300];
            throw new InvalidOperationException(
                $"netsh 执行失败 (exit code {process.ExitCode})"
                + (string.IsNullOrWhiteSpace(detail) ? "" : "：" + detail.Trim()));
        }
        return output;
    }

    private static string DecodeConsoleBytes(byte[] bytes)
    {
        if (bytes.Length == 0)
            return "";
        try
        {
            return StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            // netsh 在中文系统上通常输出 OEM 代码页（GBK）
        }

        foreach (int codePage in new[]
                 {
                     CultureInfo.CurrentCulture.TextInfo.OEMCodePage,
                     CultureInfo.CurrentCulture.TextInfo.ANSICodePage,
                 })
        {
            try
            {
                return Encoding.GetEncoding(codePage).GetString(bytes);
            }
            catch
            {
                // 继续尝试下一个代码页
            }
        }
        return Encoding.Latin1.GetString(bytes);
    }

    private static IEnumerable<string> SplitLines(string text)
    {
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } line)
            yield return line;
    }

    private static string? ValueAfterColon(string line)
    {
        int index = line.IndexOf(':');
        return index < 0 ? null : line[(index + 1)..].Trim();
    }

    private static bool LineHasKey(string line, params string[] keys) =>
        keys.Any(key => line.StartsWith(key, StringComparison.OrdinalIgnoreCase));

    private static bool ContainsAny(string text, params string[] needles) =>
        needles.Any(needle => text.Contains(needle, StringComparison.OrdinalIgnoreCase));

    private static bool IsAbsentOrOpen(string value) =>
        value.Equals("absent", StringComparison.OrdinalIgnoreCase)
        || value.Equals("none", StringComparison.OrdinalIgnoreCase)
        || value == "无";

    private sealed class ProfileDetail
    {
        public string Password { get; set; } = "";
        public bool NeedsAdmin { get; set; }
        public bool IsOpen { get; set; }
    }
}
