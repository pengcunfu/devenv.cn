using System.Diagnostics;
using System.IO;

namespace DevEnv.Host.Infrastructure;

/// <summary>
/// 启动性能追踪：设置环境变量 <c>DEVENV_STARTUP_TRACE=1</c> 时，把各阶段耗时与内存
/// 追加到 <c>%LOCALAPPDATA%\DevEnv\startup.log</c>（每次进程启动覆盖上一次）。
/// 只在排查启动 / 内存问题时开启，正常启动不做任何额外工作。
/// </summary>
internal static class StartupTrace
{
    private static readonly bool Enabled = string.Equals(
        Environment.GetEnvironmentVariable("DEVENV_STARTUP_TRACE"),
        "1",
        StringComparison.Ordinal);

    private static readonly object Gate = new();
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly DateTime ProcessStart = ResolveProcessStart();
    private static bool _headerWritten;

    public static bool IsEnabled => Enabled;

    public static void Mark(string phase)
    {
        if (!Enabled)
            return;

        lock (Gate)
        {
            try
            {
                System.IO.Directory.CreateDirectory(DirectoryPath);
                if (!_headerWritten)
                {
                    File.WriteAllText(
                        LogPath,
                        $"start={ProcessStart:O} pid={Environment.ProcessId}{Environment.NewLine}");
                    _headerWritten = true;
                }

                using var process = Process.GetCurrentProcess();
                process.Refresh();
                long elapsed = (long)(DateTime.Now - ProcessStart).TotalMilliseconds;
                long managed = GC.GetTotalMemory(forceFullCollection: false);
                File.AppendAllText(
                    LogPath,
                    $"{elapsed,7} ms  {phase,-42} ws={process.WorkingSet64 / 1048576,4} MB  " +
                    $"private={process.PrivateMemorySize64 / 1048576,4} MB  gc={managed / 1048576,4} MB{Environment.NewLine}");
            }
            catch
            {
                // 追踪失败不能影响启动
            }
        }
    }

    /// <summary>
    /// 延迟标记：用于“启动完成后 N 秒”的稳定态内存（首个 2 秒仍有预热 / JIT / GC）。
    /// </summary>
    public static void MarkDelayed(string phase, TimeSpan delay)
    {
        if (!Enabled)
            return;

        _ = Task.Delay(delay).ContinueWith(
            _ =>
            {
                try
                {
                    var dispatcher = System.Windows.Application.Current?.Dispatcher;
                    if (dispatcher is null || dispatcher.CheckAccess())
                        Mark(phase);
                    else
                        dispatcher.BeginInvoke(new Action(() => Mark(phase)));
                }
                catch
                {
                    // 应用已退出 / Dispatcher 已关闭：忽略
                }
            },
            TaskScheduler.Default);
    }

    private static string DirectoryPath =>
        System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DevEnv");

    private static string LogPath => System.IO.Path.Combine(DirectoryPath, "startup.log");

    private static DateTime ResolveProcessStart()
    {
        try
        {
            using var process = Process.GetCurrentProcess();
            return process.StartTime;
        }
        catch
        {
            return DateTime.Now - Clock.Elapsed;
        }
    }
}
