#include <windows.h>
#include <commctrl.h>
#include <mfapi.h>
#include <objbase.h>
#include <shellapi.h>

#include <string>

#include "MainWindow.h"
#include "wxcore/Log.h"
#include "wxcore/SingleInstance.h"

namespace {

int RunApp(HINSTANCE instance, int showCommand, const wchar_t* commandLine) {
    LogInit(L"WxMusic");
    LogLine(L"WinMain start");
    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);

    const HRESULT comResult = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    if (FAILED(comResult)) {
        LogError(L"CoInitializeEx failed");
        MessageBoxW(nullptr, L"COM 初始化失败。", L"WxMusic", MB_OK | MB_ICONERROR);
        return 1;
    }
    LogLine(L"COM initialized");

    INITCOMMONCONTROLSEX controls{};
    controls.dwSize = sizeof(controls);
    controls.dwICC = ICC_STANDARD_CLASSES | ICC_BAR_CLASSES | ICC_LISTVIEW_CLASSES;
    InitCommonControlsEx(&controls);

    if (FAILED(MFStartup(MF_VERSION))) {
        LogError(L"MFStartup failed");
        MessageBoxW(nullptr, L"Media Foundation 初始化失败。", L"WxMusic", MB_OK | MB_ICONERROR);
        CoUninitialize();
        return 1;
    }
    LogLine(L"MFStartup ok");

    wxcore::SingleInstance singleInstance(L"WxMusic.SingleInstance");
    if (!singleInstance.IsPrimary()) {
        wxcore::SingleInstance::ForwardTo(
            MainWindow::ClassName(),
            nullptr,
            wxcore::SingleInstance::FirstCommandLinePath(commandLine));
        MFShutdown();
        CoUninitialize();
        return 0;
    }

    int exitCode = 0;
    {
        LogLine(L"creating main window");
        MainWindow window(instance);
        const bool created = window.Create();
        LogLine(created ? L"main window created" : L"main window create failed");
        if (!created) {
            MessageBoxW(nullptr, L"主窗口创建失败。", L"WxMusic", MB_OK | MB_ICONERROR);
            exitCode = 1;
        } else {
            LogLine(L"showing main window");
            window.Show(showCommand);
            LogLine(L"main window shown");
            window.OpenFromCommandLine(commandLine ? commandLine : L"");

            MSG message{};
            while (GetMessageW(&message, nullptr, 0, 0) > 0) {
                TranslateMessage(&message);
                DispatchMessageW(&message);
            }
            LogLine(L"message loop ended");
            exitCode = static_cast<int>(message.wParam);
        }
    }

    MFShutdown();
    CoUninitialize();
    return exitCode;
}

} // namespace

int APIENTRY WinMain(HINSTANCE instance, HINSTANCE, LPSTR, int showCommand) {
    return RunApp(instance, showCommand, GetCommandLineW());
}
