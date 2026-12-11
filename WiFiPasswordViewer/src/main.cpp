#include "ui/app_ui.h"

#include <windows.h>
#include <shellapi.h>

#include <string>

namespace {

bool HasArg(int argc, wchar_t** argv, const wchar_t* flag) {
    for (int i = 1; i < argc; ++i) {
        if (_wcsicmp(argv[i], flag) == 0) return true;
    }
    return false;
}

}  // namespace

int WINAPI WinMain(HINSTANCE hInstance, HINSTANCE, LPSTR, int) {
    int argc = 0;
    wchar_t** argv = CommandLineToArgvW(GetCommandLineW(), &argc);
    if (argv && HasArg(argc, argv, L"--screenshot")) {
        std::wstring path;
        for (int i = 1; i < argc; ++i) {
            if (_wcsicmp(argv[i], L"--screenshot") == 0 && i + 1 < argc) {
                path = argv[i + 1];
                break;
            }
        }
        LocalFree(argv);
        if (path.empty()) return 2;

        AppUI app;
        if (!app.Initialize(hInstance)) return 1;
        app.SetScreenshotMode(path);
        return app.Run();
    }
    if (argv) LocalFree(argv);

    AppUI app;
    if (!app.Initialize(hInstance)) {
        MessageBoxW(nullptr, L"程序初始化失败", L"WiFi 密码查看器", MB_ICONERROR);
        return 1;
    }
    return app.Run();
}
