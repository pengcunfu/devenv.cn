using DevEnv.Core.ArpGuard.Models;

namespace DevEnv.Core;

/// <summary>由 WPF 宿主注入的 UI 回调（文件对话框、托盘、熔岩翻译、剪贴板写入等）。</summary>
public static class HostCallbacks
{
    public static Func<string?>? PickExecutable { get; set; }
    public static Func<string?>? PickFolder { get; set; }
    public static Func<string, string[]?>? PickFiles { get; set; }
    public static Func<string, string, string?>? SaveFile { get; set; }
    public static Action<bool>? OnTrayIconChanged { get; set; }
    public static Action<string?>? OnActivateTab { get; set; }
    public static Action<TranslatorRequest>? OnShowTranslator { get; set; }
    public static Action<bool>? OnShowClipboard { get; set; }
    /// <summary>显示并激活主窗口（从托盘、启动器等入口唤回）。</summary>
    public static Action? OnShowMainWindow { get; set; }
    /// <summary>兼容旧入口：打开「开发环境」独立工具窗。</summary>
    public static Action? OnShowDevelopmentWindow { get; set; }
    /// <summary>兼容旧入口：打开「网络监控」独立工具窗。</summary>
    public static Action? OnShowMonitorWindow { get; set; }
    public static Action? OnBeforeExitForUpdate { get; set; }
    public static Action? OnExitApp { get; set; }
    /// <summary>data.json 中的全局快捷键或 Win 键开关变化，宿主重新读取并注册。</summary>
    public static Action? OnGlobalHotkeysChanged { get; set; }
    public static Action<string>? SetClipboardText { get; set; }
    public static Action<string>? SetClipboardImagePath { get; set; }
    public static Action<bool>? RestartElevated { get; set; }

    // ARP 防护：后台监控发现高危事件时由宿主弹托盘气泡
    public static Action<ArpEventItem>? OnArpThreatDetected { get; set; }

    // SigXor 模块（文件快速预览 / 语音输入 / 区域截图 OCR 取色）
    /// <summary>打开文件快速预览（选择文件后弹预览浮窗）。</summary>
    public static Action? OnOpenFilePreview { get; set; }
    /// <summary>开始区域截图（选区 → OCR / 取色 / 保存）。</summary>
    public static Action? OnOpenScreenshot { get; set; }
    /// <summary>打开模块设置窗口的指定页签（常规 / 语音与截屏 / 服务与模型）。</summary>
    public static Action<SettingsSection>? OnOpenSigXorSettings { get; set; }
    /// <summary>打开模块更新窗口。</summary>
    public static Action? OnOpenSigXorUpdate { get; set; }
}
