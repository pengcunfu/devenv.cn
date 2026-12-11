namespace DevEnv.Host.Infrastructure;

/// <summary>
/// 内置工具与实用工具的只读目录。
/// SPA 的菜单、占位页和启动页路由都从这里取数据，不再依赖旧 WPF 启动器 ViewModel。
/// </summary>
public static class ToolCatalog
{
    /// <summary>工具 id、显示名、分类、说明、Segoe MDL2 字形与彩色图标底色。</summary>
    public static IReadOnlyList<(string Key, string Name, string Category, string Description, string Glyph, string Color)>
        BuiltinDefinitions { get; } =
    [
        ("network", "网络监控", "监控", "按进程查看连接与速率", "", "#2563EB"),
        ("processes", "进程监控", "监控", "CPU / 内存与结束进程", "", "#7C3AED"),
        ("services", "服务监控", "监控", "Windows 服务启停与启动类型", "", "#0891B2"),
        ("ports", "端口管理", "监控", "查看占用并结束进程", "", "#0369A1"),
        ("speed", "网络测速", "监控", "延迟、下载与上传测速", "", "#CA8A04"),
        ("translator", "熔岩翻译", "窗口入口", "翻译剪贴板文本", "", "#EA580C"),
        ("clipboard", "熔岩剪贴板", "窗口入口", "剪贴板历史与图片", "", "#7C3AED"),
    ];

    /// <summary>实用工具目录（只进顶部菜单）。</summary>
    public static IReadOnlyList<(string Key, string Name, string Category, string Description, string Glyph, string Color)>
        UtilityDefinitions { get; } =
    [
        ("json", "JSON 格式化器", "文本与编码", "格式化与校验 JSON", "", "#0891B2"),
        ("codec", "编码工具箱", "文本与编码", "编解码 / 加解密 / 哈希 / 时间", "", "#4F46E5"),
        ("regex", "正则测试器", "文本与编码", "校验表达式与捕获组", "", "#0EA5E9"),
        ("wx-note", "WxNote 记事本", "文本与编码", "轻量纯文本编辑与编码识别", "", "#0891B2"),
        ("text-diff", "文本对比", "文本与编码", "逐行比较两段文本", "", "#7C3AED"),
        ("image", "图像格式转换器", "文件与图像", "图像格式转换与压缩", "", "#16A34A"),
        ("hash", "文件哈希计算器", "文件与图像", "计算文件校验值", "", "#475569"),
        ("file-tools", "文件解锁与粉碎", "文件与图像", "解除占用与安全粉碎", "", "#0369A1"),
        ("batch-rename", "批量重命名", "文件与图像", "按规则批量修改文件名", "", "#B45309"),
        ("color", "颜色工具", "文件与图像", "HEX / RGB / HSL 互转", "", "#DB2777"),
        ("wx-image", "WxImage 图片查看器", "媒体与文档", "轻量图片查看、缩放与全屏", "", "#0EA5E9"),
        ("wx-music", "WxMusic 音乐播放器", "媒体与文档", "本地音乐、歌词与播放列表", "", "#7C3AED"),
        ("wx-video", "WxVideo 视频播放器", "媒体与文档", "本地视频播放与全屏", "", "#DC2626"),
        ("hosts", "Hosts 文件编辑器", "系统维护", "编辑系统 hosts 解析记录", "", "#DC2626"),
        ("disk-cleaner", "C 盘清理", "系统维护", "清理临时文件与系统缓存", "", "#65A30D"),
        ("startup", "启动项管理", "系统维护", "查看与管理开机启动项", "", "#CA8A04"),
        ("context-menu", "右键菜单管理", "系统维护", "自定义资源管理器右键菜单", "", "#6B7280"),
        ("net-repair", "断网修复", "系统维护", "诊断并修复常见断网问题", "", "#B91C1C"),
        ("arp-guard", "ARP 防护", "系统维护", "检测 ARP 欺骗并锁定网关", "", "#DC2626"),
        ("wifi-password", "WiFi 密码查看器", "系统维护", "查看本机已保存的 WiFi 密码", "", "#0369A1"),
        ("sysinfo", "系统信息", "系统维护", "查看硬件与系统快照", "", "#0F766E"),
    ];

    /// <summary>已注册的工具 id 与标题，供 bridge 判定 action 与计数。</summary>
    public static IReadOnlyList<(string Id, string Title)> Tools { get; } =
    [
        ("network", "网络监控"),
        ("processes", "进程监控"),
        ("services", "服务监控"),
        ("ports", "端口管理"),
        ("speed", "网络测速"),
        ("net-repair", "断网修复"),
        ("arp-guard", "ARP 防护"),
        ("json", "JSON 格式化器"),
        ("hosts", "Hosts 文件编辑器"),
        ("hash", "文件哈希计算器"),
        ("codec", "编码工具箱"),
        ("file-tools", "文件解锁与粉碎"),
        ("disk-cleaner", "C 盘清理"),
        ("image", "图像格式转换器"),
        ("startup", "启动项管理"),
        ("context-menu", "右键菜单管理"),
        ("regex", "正则测试器"),
        ("text-diff", "文本对比"),
        ("batch-rename", "批量重命名"),
        ("color", "颜色工具"),
        ("sysinfo", "系统信息"),
        ("wifi-password", "WiFi 密码查看器"),
        ("wx-image", "WxImage 图片查看器"),
        ("wx-music", "WxMusic 音乐播放器"),
        ("wx-video", "WxVideo 视频播放器"),
        ("wx-note", "WxNote 记事本"),
    ];

    public static bool IsTool(string id) =>
        Tools.Any(tool => string.Equals(tool.Id, id, StringComparison.OrdinalIgnoreCase));
}
