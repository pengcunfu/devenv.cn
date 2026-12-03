namespace DevEnv.Core.LavaEnv.Models
{
    /// <summary>内置资源文件名。源码在 LavaEnv/Resources，编译时嵌入 exe，运行时解压到本地缓存。</summary>
    public static class ResourcePaths
    {
        public const string SoftwareCatalogFile = "software_config.json";
        public const string ProcessesConfigFile = "processes_config.json";
        /// <summary>镜像源清单模板，首次运行时复制到文档\FNSoftware\DevEnv\mirrors_config.json</summary>
        public const string MirrorsConfigFile = "mirrors_config.json";
        /// <summary>默认配置模板，首次运行时复制到文档\FNSoftware\DevEnv\config.json</summary>
        public const string DefaultConfigFile = "config.json";
        public const string Bundled7zrExe = "tools/7zr.exe";

        public static string ResourcesDirectory => BundledResources.Root;

        public static string GetBundledResourcePath(string fileName) =>
            BundledResources.GetPath(fileName);
    }
}
