#include <windows.h>
#include <commctrl.h>
#include <objbase.h>

#include "NoteWindow.h"
#include "wxcore/Log.h"
#include "wxcore/SingleInstance.h"

int APIENTRY WinMain(HINSTANCE instance, HINSTANCE, LPSTR, int showCommand) {
    LogInit(L"WxNote");
    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);

    const HRESULT com = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    if (FAILED(com)) {
        LogError(L"CoInitializeEx failed");
        MessageBoxW(nullptr, L"COM 初始化失败。", L"WxNote", MB_OK | MB_ICONERROR);
        return 1;
    }

    INITCOMMONCONTROLSEX controls{};
    controls.dwSize = sizeof(controls);
    controls.dwICC = ICC_STANDARD_CLASSES | ICC_BAR_CLASSES;
    InitCommonControlsEx(&controls);

    const wchar_t* commandLine = GetCommandLineW();
    wxcore::SingleInstance singleInstance(L"WxNote.SingleInstance");
    if (!singleInstance.IsPrimary()) {
        wxcore::SingleInstance::ForwardTo(
            NoteWindow::ClassName(),
            nullptr,
            wxcore::SingleInstance::FirstCommandLinePath(commandLine));
        CoUninitialize();
        return 0;
    }

    int exitCode = 0;
    {
        NoteWindow window(instance);
        if (!window.Create()) {
            MessageBoxW(nullptr, L"主窗口创建失败。", L"WxNote", MB_OK | MB_ICONERROR);
            exitCode = 1;
        } else {
            window.Show(showCommand);
            window.OpenFromCommandLine(commandLine ? commandLine : L"");

            MSG message{};
            while (GetMessageW(&message, nullptr, 0, 0) > 0) {
                if (window.PreTranslateMessage(&message)) {
                    continue;
                }
                TranslateMessage(&message);
                DispatchMessageW(&message);
            }
            exitCode = static_cast<int>(message.wParam);
        }
    }

    CoUninitialize();
    return exitCode;
}
