#include "wxcore/SingleInstance.h"

#include <shellapi.h>

#include "wxcore/Messages.h"

namespace wxcore {

SingleInstance::SingleInstance(const wchar_t* mutexName) {
    if (!mutexName || mutexName[0] == L'\0') {
        return;
    }
    mutex_ = CreateMutexW(nullptr, TRUE, mutexName);
    if (!mutex_) {
        return;
    }
    primary_ = GetLastError() != ERROR_ALREADY_EXISTS;
}

SingleInstance::~SingleInstance() {
    if (mutex_) {
        if (primary_) {
            ReleaseMutex(mutex_);
        }
        CloseHandle(mutex_);
        mutex_ = nullptr;
    }
}

void SingleInstance::ForwardTo(
    const wchar_t* windowClass,
    const wchar_t* windowTitle,
    const std::wstring& path) {
    HWND window = FindWindowW(windowClass, windowTitle);
    if (!window) {
        return;
    }
    if (!path.empty()) {
        COPYDATASTRUCT data{};
        data.dwData = kCopyDataMagic;
        data.cbData = static_cast<DWORD>((path.size() + 1) * sizeof(wchar_t));
        data.lpData = const_cast<wchar_t*>(path.c_str());
        SendMessageW(window, WM_COPYDATA, 0, reinterpret_cast<LPARAM>(&data));
    }
    ShowWindow(window, SW_RESTORE);
    SetForegroundWindow(window);
}

std::wstring SingleInstance::FirstCommandLinePath(const wchar_t* commandLine) {
    if (!commandLine || commandLine[0] == L'\0') {
        return {};
    }
    int argc = 0;
    LPWSTR* argv = CommandLineToArgvW(commandLine, &argc);
    if (!argv) {
        return {};
    }
    std::wstring result;
    if (argc > 1 && argv[1] && argv[1][0] != L'-') {
        result = argv[1];
    }
    LocalFree(argv);
    return result;
}

} // namespace wxcore
