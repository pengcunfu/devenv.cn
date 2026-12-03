namespace DevEnv.Core;

/// <summary>
/// 宿主程序集与可执行文件标识。只用于定位当前进程的输出文件；
/// 用户数据目录仍由 <see cref="AppPaths.AppDirectoryName"/>（DevEnv）决定，不要混用。
/// </summary>
public static class HostIdentity
{
    /// <summary>程序集名 / 进程名 / 可执行文件名（不含扩展名）。</summary>
    public const string Name = "燧岚开发盒子";

    public const string ExecutableFileName = Name + ".exe";

    public const string AssemblyFileName = Name + ".dll";
}
