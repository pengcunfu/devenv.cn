using System.Diagnostics;
using System.Text;

namespace DevEnv.Core.NetworkRepair.Services;

/// <summary>一条外部命令的执行结果（netsh / ipconfig / ping 等）。</summary>
public sealed class CommandResult
{
    public required string FileName { get; init; }
    public required string Arguments { get; init; }
    public int ExitCode { get; init; }
    public string StdOut { get; init; } = string.Empty;
    public string StdErr { get; init; } = string.Empty;
    public bool TimedOut { get; init; }

    public bool Succeeded => !TimedOut && ExitCode == 0;

    public string Output => string.IsNullOrWhiteSpace(StdOut) ? StdErr : StdOut;

    public string OneLineOutput
    {
        get
        {
            var text = Output.Replace("\r", " ").Replace("\n", " ").Trim();
            while (text.Contains("  ", StringComparison.Ordinal))
                text = text.Replace("  ", " ");
            return text;
        }
    }

    /// <summary>界面上回显的一行：命令 + 结果摘要。</summary>
    public string CommandLine => $"{FileName} {Arguments}".Trim();
}

/// <summary>
/// 断网修复用到的进程调用。命令一律不经过 shell，避免引号与路径转义问题；
/// 输出按系统 ANSI 代码页解码（中文 Windows 的 netsh / ipconfig 输出是 GBK）。
/// </summary>
public static class NetworkRepairRunner
{
    private static readonly Encoding AnsiEncoding = CreateAnsiEncoding();

    static NetworkRepairRunner()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public static async Task<CommandResult> RunAsync(
        string fileName,
        string arguments,
        int timeoutMs = 60_000,
        CancellationToken token = default)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = AnsiEncoding,
            StandardErrorEncoding = AnsiEncoding,
        };

        try
        {
            using var process = Process.Start(startInfo);
            if (process is null)
                return Failed(fileName, arguments, "无法启动进程");

            var stdout = process.StandardOutput.ReadToEndAsync(token);
            var stderr = process.StandardError.ReadToEndAsync(token);

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(timeoutMs);
            try
            {
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                TryKill(process);
                return new CommandResult
                {
                    FileName = fileName,
                    Arguments = arguments,
                    ExitCode = -1,
                    TimedOut = true,
                    StdOut = await SafeRead(stdout),
                    StdErr = await SafeRead(stderr),
                };
            }

            return new CommandResult
            {
                FileName = fileName,
                Arguments = arguments,
                ExitCode = process.ExitCode,
                StdOut = await SafeRead(stdout),
                StdErr = await SafeRead(stderr),
            };
        }
        catch (Exception ex)
        {
            return Failed(fileName, arguments, ex.Message);
        }
    }

    private static CommandResult Failed(string fileName, string arguments, string error) => new()
    {
        FileName = fileName,
        Arguments = arguments,
        ExitCode = -1,
        StdErr = error,
    };

    private static async Task<string> SafeRead(Task<string> task)
    {
        try
        {
            return await task.ConfigureAwait(false);
        }
        catch
        {
            return string.Empty;
        }
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
        catch
        {
            // 超时收尾，杀不掉就交给系统
        }
    }

    private static Encoding CreateAnsiEncoding()
    {
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(0);
        }
        catch
        {
            return Encoding.Latin1;
        }
    }
}