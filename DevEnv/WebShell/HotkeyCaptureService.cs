using System.Runtime.InteropServices;
using System.Windows.Threading;
using DevEnv.Core.Input;

namespace DevEnv.Host.WebShell;

/// <summary>
/// 宿主侧快捷键录制：安装临时 WH_KEYBOARD_LL，捕获下一组组合键。
/// 录制期间通过 <see cref="HotkeyCaptureState"/> 挂起 RegisterHotKey 与 SigXor 钩子，
/// 结果经 UI 线程回调给 bridge，Vue 只负责显示。
/// </summary>
internal sealed class HotkeyCaptureService : IDisposable
{
    private const int WhKeyboardLl = 13;
    private const int WmKeyDown = 0x0100;
    private const int WmSysKeyDown = 0x0104;
    private const uint LlkhfInjected = 0x10;
    private const int VkEscape = 0x1B;

    private static readonly bool AllowInjected = string.Equals(
        Environment.GetEnvironmentVariable("DEVENV_ALLOW_INJECTED_HOTKEYS"),
        "1",
        StringComparison.Ordinal);

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    private readonly Dispatcher _dispatcher;
    private readonly Action<HotkeyCaptureResult> _completed;
    private readonly LowLevelKeyboardProc _proc;
    private IntPtr _hookId;
    private IDisposable? _captureScope;
    private bool _finished;

    public HotkeyCaptureService(Dispatcher dispatcher, Action<HotkeyCaptureResult> completed)
    {
        _dispatcher = dispatcher;
        _completed = completed;
        _proc = HookCallback;
    }

    public bool Start()
    {
        if (_hookId != IntPtr.Zero)
            return true;

        // 先挂起全局热键，再装钩子；否则录制开始瞬间按到旧组合键仍会触发原动作。
        _captureScope = HotkeyCaptureState.Begin();
        _hookId = SetWindowsHookEx(WhKeyboardLl, _proc, GetModuleHandle(null), 0);
        if (_hookId != IntPtr.Zero)
            return true;

        _captureScope.Dispose();
        _captureScope = null;
        return false;
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && lParam != IntPtr.Zero
            && wParam.ToInt32() is WmKeyDown or WmSysKeyDown)
        {
            var data = Marshal.PtrToStructure<KbdLlHookStruct>(lParam);
            bool injected = (data.flags & LlkhfInjected) != 0;
            if (!injected || AllowInjected)
            {
                int virtualKey = (int)data.vkCode;

                // 修饰键放行，让系统更新 Ctrl/Alt/Shift/Win 的按下状态；
                // 最终的非修饰键与 Esc 在录制期间吞掉，避免输入到别的程序。
                if (!HotkeyParser.IsModifierKey(virtualKey))
                {
                    // 修饰键状态必须在钩子回调里同步读取；投递到 UI 线程时用户可能已经松开。
                    HotkeyModifiers modifiers = GetModifiers();
                    _dispatcher.BeginInvoke(
                        new Action(() => OnKeyDown(virtualKey, modifiers)),
                        DispatcherPriority.Input);
                    return (IntPtr)1;
                }
            }
        }

        return CallNextHookEx(_hookId, nCode, wParam, lParam);
    }

    private void OnKeyDown(int virtualKey, HotkeyModifiers modifiers)
    {
        if (_finished)
            return;

        if (virtualKey == VkEscape)
        {
            Finish(HotkeyCaptureResult.Cancel());
            return;
        }

        var gesture = new HotkeyGesture(modifiers, virtualKey);
        HotkeyValidationResult validation = HotkeyValidator.Validate(gesture);
        if (!validation.IsValid)
        {
            Finish(HotkeyCaptureResult.Fail(validation.Message ?? "快捷键无效。"));
            return;
        }

        Finish(HotkeyCaptureResult.Ok(HotkeyParser.FormatCanonical(gesture)));
    }

    private static HotkeyModifiers GetModifiers()
    {
        HotkeyModifiers modifiers = HotkeyModifiers.None;
        if (IsDown(0x11)) modifiers |= HotkeyModifiers.Control; // VK_CONTROL
        if (IsDown(0x10)) modifiers |= HotkeyModifiers.Shift;   // VK_SHIFT
        if (IsDown(0x12)) modifiers |= HotkeyModifiers.Alt;     // VK_MENU
        if (IsDown(0x5B) || IsDown(0x5C)) modifiers |= HotkeyModifiers.Windows;
        return modifiers;
    }

    private static bool IsDown(int virtualKey) => (GetAsyncKeyState(virtualKey) & 0x8000) != 0;

    private void Finish(HotkeyCaptureResult result)
    {
        if (_finished)
            return;
        _finished = true;

        Uninstall();
        _captureScope?.Dispose();
        _captureScope = null;

        try
        {
            _completed(result);
        }
        catch
        {
            // 回调异常不能冒泡到消息循环
        }
    }

    private void Uninstall()
    {
        if (_hookId == IntPtr.Zero)
            return;
        UnhookWindowsHookEx(_hookId);
        _hookId = IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_finished)
            return;
        _finished = true;
        Uninstall();
        _captureScope?.Dispose();
        _captureScope = null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KbdLlHookStruct
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);
}

internal readonly record struct HotkeyCaptureResult(
    bool Success,
    bool Cancelled,
    string Hotkey,
    string? Error)
{
    public static HotkeyCaptureResult Ok(string hotkey) => new(true, false, hotkey, null);

    public static HotkeyCaptureResult Cancel() => new(false, true, "", null);

    public static HotkeyCaptureResult Fail(string error) => new(false, false, "", error);
}
