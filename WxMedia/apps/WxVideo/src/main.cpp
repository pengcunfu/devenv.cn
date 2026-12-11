#include <windows.h>
#include <commctrl.h>
#include <mfapi.h>
#include <objbase.h>

#include "VideoPlayerWindow.h"
#include "wxcore/Log.h"
#include "wxcore/SingleInstance.h"

int APIENTRY WinMain(HINSTANCE instance, HINSTANCE, LPSTR, int showCommand) {
    LogInit(L"WxVideo");
    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);

    const HRESULT com = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    if (FAILED(com)) {
        LogError(L"CoInitializeEx failed");
        MessageBoxW(nullptr, L"COM 初始化失败。", L"WxVideo", MB_OK | MB_ICONERROR);
        return 1;
    }

    INITCOMMONCONTROLSEX controls{};
    controls.dwSize = sizeof(controls);
    controls.dwICC = ICC_STANDARD_CLASSES | ICC_BAR_CLASSES;
    InitCommonControlsEx(&controls);

    if (FAILED(MFStartup(MF_VERSION))) {
        LogError(L"MFStartup failed");
        MessageBoxW(nullptr, L"Media Foundation 初始化失败。", L"WxVideo", MB_OK | MB_ICONERROR);
        CoUninitialize();
        return 1;
    }

    const wchar_t* commandLine = GetCommandLineW();
    wxcore::SingleInstance singleInstance(L"WxVideo.SingleInstance");
    if (!singleInstance.IsPrimary()) {
        wxcore::SingleInstance::ForwardTo(
            VideoPlayerWindow::ClassName(),
            nullptr,
            wxcore::SingleInstance::FirstCommandLinePath(commandLine));
        MFShutdown();
        CoUninitialize();
        return 0;
    }

    int exitCode = 0;
    {
        VideoPlayerWindow window(instance);
        if (!window.Create()) {
            MessageBoxW(nullptr, L"主窗口创建失败。", L"WxVideo", MB_OK | MB_ICONERROR);
            exitCode = 1;
        } else {
            window.Show(showCommand);
            window.OpenFromCommandLine(commandLine ? commandLine : L"");

            MSG message{};
            while (GetMessageW(&message, nullptr, 0, 0) > 0) {
                TranslateMessage(&message);
                DispatchMessageW(&message);
            }
            exitCode = static_cast<int>(message.wParam);
        }
    }

    MFShutdown();
    CoUninitialize();
    return exitCode;
}
