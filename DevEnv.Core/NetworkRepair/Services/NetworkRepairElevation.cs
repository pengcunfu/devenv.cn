using System.Text.Json;
using System.Text.Json.Serialization;
using DevEnv.Core.NetworkRepair.Models;

namespace DevEnv.Core.NetworkRepair.Services;

/// <summary>一次提权修复的请求 / 结果文件。</summary>
internal sealed class ElevatedRepairRequest
{
    [JsonPropertyName("requests")]
    public List<RepairStepRequest> Requests { get; set; } = [];

    [JsonPropertyName("result_file")]
    public string ResultFile { get; set; } = string.Empty;
}

internal sealed class RepairStepRequest
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    /// <summary>dns / adapter / firewall / service / hosts 等；为空或其它值表示普通命令。</summary>
    [JsonPropertyName("kind")]
    public string Kind { get; set; } = string.Empty;

    [JsonPropertyName("file_name")]
    public string FileName { get; set; } = string.Empty;

    [JsonPropertyName("arguments")]
    public string Arguments { get; set; } = string.Empty;

    /// <summary>适配器名称（adapter / dns 动作按名称定位）。</summary>
    [JsonPropertyName("adapter")]
    public string Adapter { get; set; } = string.Empty;

    /// <summary>dns 动作的首选服务器。</summary>
    [JsonPropertyName("primary")]
    public string Primary { get; set; } = string.Empty;

    /// <summary>dns 动作的备用服务器，可为空。</summary>
    [JsonPropertyName("secondary")]
    public string Secondary { get; set; } = string.Empty;

    /// <summary>超时（毫秒），默认 60 秒。</summary>
    [JsonPropertyName("timeout_ms")]
    public int TimeoutMs { get; set; } = 60_000;
}

internal sealed class ElevatedRepairResult
{
    [JsonPropertyName("succeeded")]
    public bool Succeeded { get; set; }

    [JsonPropertyName("summary")]
    public string Summary { get; set; } = string.Empty;

    [JsonPropertyName("actions")]
    public List<RepairActionViewDto> Actions { get; set; } = [];

    [JsonPropertyName("requires_restart")]
    public bool RequiresRestart { get; set; }
}

internal sealed class RepairActionViewDto
{
    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("detail")]
    public string Detail { get; set; } = string.Empty;

    [JsonPropertyName("succeeded")]
    public bool Succeeded { get; set; }
}

/// <summary>
/// 断网修复的提权执行通道：普通权限发起修复时写一份请求 JSON，
/// 用 <c>runas</c> 拉起自身的 <c>--network-repair-apply &lt;请求文件&gt;</c> 助手模式，
/// 子进程按步骤执行并回写结果文件。与右键菜单管理的提权子进程是同一套做法。
/// </summary>
public static class NetworkRepairElevation
{
    public const string Argument = "--network-repair-apply";

    /// <summary>执行一组需要管理员权限的修复步骤，返回合并后的结果。</summary>
    internal static async Task<RepairOutcome> RunElevatedAsync(
        string title,
        IReadOnlyList<RepairStepRequest> steps,
        CancellationToken token = default)
    {
        var tag = Guid.NewGuid().ToString("N");
        var requestFile = Path.Combine(Path.GetTempPath(), $"devenv_netrepair_{tag}.json");
        var resultFile = Path.Combine(Path.GetTempPath(), $"devenv_netrepair_result_{tag}.json");

        try
        {
            var request = new ElevatedRepairRequest
            {
                Requests = steps.ToList(),
                ResultFile = resultFile,
            };
            await File.WriteAllTextAsync(requestFile, JsonSerializer.Serialize(request), token)
                .ConfigureAwait(false);

            var self = ResolveSelf();
            if (self is null)
                return RepairOutcome.Fail(title, "无法确定当前程序路径");
            var (fileName, prefix) = self.Value;

            var startInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = fileName,
                Arguments = $"{prefix}\"{Argument}\" \"{requestFile}\"",
                Verb = "runas",
                UseShellExecute = true,
            };

            using var process = System.Diagnostics.Process.Start(startInfo);
            if (process is null)
                return RepairOutcome.Fail(title, "无法启动管理员进程");

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(4));
            try
            {
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    if (!process.HasExited)
                        process.Kill(entireProcessTree: true);
                }
                catch
                {
                    // 超时收尾
                }
                return RepairOutcome.Fail(title, "管理员操作超时，请重试");
            }

            if (!File.Exists(resultFile))
                return RepairOutcome.Fail(title, "未获得管理员权限，操作未执行");

            var result = JsonSerializer.Deserialize<ElevatedRepairResult>(
                await File.ReadAllTextAsync(resultFile, token).ConfigureAwait(false));
            if (result is null)
                return RepairOutcome.Fail(title, "管理员进程未返回结果");

            return new RepairOutcome
            {
                Title = title,
                Succeeded = result.Succeeded,
                Summary = result.Summary,
                RequiresRestart = result.RequiresRestart,
                Actions = result.Actions.Select(a => new RepairActionView
                {
                    Title = a.Title,
                    Detail = a.Detail,
                    Succeeded = a.Succeeded,
                }).ToList(),
            };
        }
        catch (Exception ex)
        {
            return RepairOutcome.Fail(title, $"请求管理员权限失败：{ex.Message}");
        }
        finally
        {
            TryDelete(requestFile);
            TryDelete(resultFile);
        }
    }

    /// <summary>提权子进程入口：读取请求，逐条执行，回写结果后返回退出码。</summary>
    public static int ExecuteElevatedRequest(string requestFile)
    {
        var result = new ElevatedRepairResult();
        string resultFile = string.Empty;
        try
        {
            var request = JsonSerializer.Deserialize<ElevatedRepairRequest>(File.ReadAllText(requestFile))
                ?? throw new InvalidOperationException("提权请求数据无效");
            resultFile = request.ResultFile;

            var actions = new List<RepairActionViewDto>();
            var requiresRestart = false;
            foreach (var step in request.Requests)
            {
                var (ok, detail, restart) = ExecuteStep(step).GetAwaiter().GetResult();
                actions.Add(new RepairActionViewDto
                {
                    Title = StepTitle(step),
                    Detail = detail,
                    Succeeded = ok,
                });
                requiresRestart |= restart;
            }

            result.Succeeded = actions.Count > 0 && actions.All(a => a.Succeeded);
            result.RequiresRestart = requiresRestart;
            result.Actions = actions;
            result.Summary = result.Succeeded
                ? $"已完成 {actions.Count} 项操作"
                : $"部分操作失败：{actions.FirstOrDefault(a => !a.Succeeded)?.Detail ?? "未知原因"}";
        }
        catch (Exception ex)
        {
            result.Succeeded = false;
            result.Summary = ex.Message;
        }

        try
        {
            if (!string.IsNullOrWhiteSpace(resultFile))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(resultFile)!);
                File.WriteAllText(resultFile, JsonSerializer.Serialize(result));
            }
        }
        catch
        {
            // 结果写不回去时主进程会报「未获得结果」
        }

        return result.Succeeded ? 0 : 1;
    }

    private static string StepTitle(RepairStepRequest step) =>
        string.IsNullOrWhiteSpace(step.Id) ? step.FileName : step.Id;

    /// <summary>在当前（通常已提权的）进程里执行一步，供服务层复用。</summary>
    internal static (bool Ok, string Detail, bool RequiresRestart) ExecuteLocalStep(RepairStepRequest step) =>
        ExecuteStep(step).GetAwaiter().GetResult();

    internal static string StepCommandLine(RepairStepRequest step) =>
        $"{step.FileName} {step.Arguments}".Trim();

    /// <summary>
    /// 解析「以管理员身份重新拉起自己」的可执行文件与参数前缀。
    /// 单文件发布时是 燧岚开发盒子.exe；`dotnet run` 调试时 ProcessPath 是 dotnet.exe，
    /// 需要先带上 燧岚开发盒子.dll 才能进入本程序的入口。
    /// </summary>
    private static (string FileName, string Prefix)? ResolveSelf()
    {
        var processPath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(processPath))
            return null;

        if (Path.GetFileNameWithoutExtension(processPath)
            .Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            var dll = Path.Combine(AppContext.BaseDirectory, HostIdentity.AssemblyFileName);
            return File.Exists(dll) ? (processPath, $"\"{dll}\" ") : null;
        }

        return (processPath, string.Empty);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // 临时文件删不掉不影响结果读取
        }
    }

    private static async Task<(bool Ok, string Detail, bool RequiresRestart)> ExecuteStep(RepairStepRequest step)
    {
        try
        {
            switch (step.Kind.ToLowerInvariant())
            {
                case "dns":
                    return ExecuteDns(step);
                case "adapter":
                    return ExecuteAdapter(step);
                case "firewall":
                    return ExecuteFirewall(step);
                case "service":
                    return ExecuteService(step);
                case "hosts":
                    return ExecuteHosts(step);
                default:
                    return await ExecuteCommand(step).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            return (false, ex.Message, false);
        }
    }

    private static async Task<(bool, string, bool)> ExecuteCommand(RepairStepRequest step)
    {
        var result = await NetworkRepairRunner
            .RunAsync(step.FileName, step.Arguments, step.TimeoutMs)
            .ConfigureAwait(false);
        var detail = result.Succeeded
            ? FirstMeaningfulLine(result.Output) ?? "成功"
            : FirstMeaningfulLine(result.Output) ?? $"退出码 {result.ExitCode}";
        var restart = result.Succeeded
            && (step.Arguments.Contains("winsock", StringComparison.OrdinalIgnoreCase)
                || step.Arguments.Contains("ip reset", StringComparison.OrdinalIgnoreCase));
        return (result.Succeeded, detail, restart);
    }

    private static (bool, string, bool) ExecuteDns(RepairStepRequest step)
    {
        if (string.IsNullOrWhiteSpace(step.Adapter))
            return (false, "未指定网络适配器", false);

        var name = step.Adapter.Replace("\"", string.Empty);
        var primary = step.Primary.Trim();
        if (primary.Length == 0)
        {
            var reset = NetworkRepairRunner
                .RunAsync("netsh", $"interface ipv4 set dnsservers name=\"{name}\" source=dhcp", 30_000)
                .GetAwaiter().GetResult();
            return (reset.Succeeded, reset.Succeeded ? "已恢复自动获取 DNS" : reset.OneLineOutput, false);
        }

        var args = $"interface ipv4 set dnsservers name=\"{name}\" source=static address={primary} register=primary validate=no";
        var set = NetworkRepairRunner.RunAsync("netsh", args, 30_000).GetAwaiter().GetResult();
        if (!set.Succeeded)
            return (false, set.OneLineOutput, false);

        if (!string.IsNullOrWhiteSpace(step.Secondary))
        {
            var addArgs = $"interface ipv4 add dnsservers name=\"{name}\" address={step.Secondary.Trim()} index=2 validate=no";
            NetworkRepairRunner.RunAsync("netsh", addArgs, 30_000).GetAwaiter().GetResult();
        }

        return (true, $"已设置为首选 {primary}" + (string.IsNullOrWhiteSpace(step.Secondary)
            ? string.Empty
            : $"、备用 {step.Secondary.Trim()}"), false);
    }

    private static (bool, string, bool) ExecuteAdapter(RepairStepRequest step)
    {
        var action = string.Equals(step.Arguments, "disable", StringComparison.OrdinalIgnoreCase)
            ? "disable"
            : "enable";
        var name = step.Adapter.Replace("\"", string.Empty);
        if (string.IsNullOrWhiteSpace(name))
            return (false, "未指定网络适配器", false);

        // 新版 Windows 推荐 PowerShell 的 Enable-NetAdapter / Disable-NetAdapter，
        // 它按适配器名称定位，不受中英文系统 netsh 语法差异影响。
        var psAction = action == "disable" ? "Disable-NetAdapter" : "Enable-NetAdapter";
        var escaped = name.Replace("'", "''");
        var psArgs = $"-NoProfile -NonInteractive -Command \"{psAction} -Name '{escaped}' -Confirm:$false\"";
        var ps = NetworkRepairRunner.RunAsync("powershell.exe", psArgs, 60_000).GetAwaiter().GetResult();
        if (ps.Succeeded)
            return (true, action == "disable" ? "已禁用适配器" : "已启用适配器", false);

        var netshArgs = $"interface set interface name=\"{name}\" admin={(action == "disable" ? "disabled" : "enabled")}";
        var netsh = NetworkRepairRunner.RunAsync("netsh", netshArgs, 45_000).GetAwaiter().GetResult();
        return netsh.Succeeded
            ? (true, action == "disable" ? "已禁用适配器" : "已启用适配器", false)
            : (false, FirstMeaningfulLine(netsh.Output) ?? FirstMeaningfulLine(ps.Output) ?? "切换适配器失败", false);
    }

    private static (bool, string, bool) ExecuteFirewall(RepairStepRequest step)
    {
        var args = step.Arguments.Equals("disable", StringComparison.OrdinalIgnoreCase)
            ? "advfirewall set allprofiles state off"
            : "advfirewall set allprofiles state on";
        var result = NetworkRepairRunner.RunAsync("netsh", args, 30_000).GetAwaiter().GetResult();
        return (result.Succeeded, result.Succeeded
            ? (args.EndsWith("off") ? "已临时关闭防火墙" : "已开启防火墙")
            : result.OneLineOutput, false);
    }

    private static (bool, string, bool) ExecuteService(RepairStepRequest step)
    {
        var result = NetworkRepairRunner
            .RunAsync("sc.exe", step.Arguments, 30_000)
            .GetAwaiter().GetResult();
        return (result.Succeeded, FirstMeaningfulLine(result.Output) ?? "完成", false);
    }

    /// <summary>清理 hosts 中的敏感域名改写：提权下才会被调用。</summary>
    private static (bool, string, bool) ExecuteHosts(RepairStepRequest step)
    {
        try
        {
            var (changed, backupPath) = HostsInspector.Clean(backup: true);
            if (!changed)
                return (true, "Hosts 没有需要清理的条目", false);
            return (true, $"已清理可疑条目，备份：{backupPath}", false);
        }
        catch (UnauthorizedAccessException)
        {
            return (false, "需要管理员权限才能写入 Hosts", false);
        }
    }

    private static string? FirstMeaningfulLine(string? output)
    {
        if (string.IsNullOrWhiteSpace(output))
            return null;
        return output
            .Replace("\r", "\n")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault(line => line.Length > 0 && !line.StartsWith("---", StringComparison.Ordinal));
    }
}