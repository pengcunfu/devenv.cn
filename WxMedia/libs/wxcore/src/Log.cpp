#include "wxcore/Log.h"

#include <windows.h>
#include <shlobj.h>

#include <mutex>
#include <string>

#include "wxcore/Utf.h"

namespace {

constexpr DWORD kMaxLogBytes = 1 * 1024 * 1024;
constexpr int kKeepRotated = 3;

std::mutex g_mutex;
std::wstring g_appName = L"WxMedia";

std::wstring LogDirectory() {
    wchar_t localAppData[MAX_PATH] = {};
    if (SUCCEEDED(SHGetFolderPathW(nullptr, CSIDL_LOCAL_APPDATA, nullptr, SHGFP_TYPE_CURRENT, localAppData))) {
        const std::wstring root = std::wstring(localAppData) + L"\\" + g_appName;
        const std::wstring logs = root + L"\\logs";
        CreateDirectoryW(root.c_str(), nullptr);
        CreateDirectoryW(logs.c_str(), nullptr);
        return logs;
    }
    return L".";
}

std::wstring LogFilePath() {
    return LogDirectory() + L"\\app.log";
}

std::wstring RotatedPath(int index) {
    return LogDirectory() + L"\\app.log." + std::to_wstring(index);
}

void RotateIfNeeded(const std::wstring& path) {
    WIN32_FILE_ATTRIBUTE_DATA attrs{};
    if (!GetFileAttributesExW(path.c_str(), GetFileExInfoStandard, &attrs)) {
        return;
    }
    ULARGE_INTEGER size{};
    size.HighPart = attrs.nFileSizeHigh;
    size.LowPart = attrs.nFileSizeLow;
    if (size.QuadPart < kMaxLogBytes) {
        return;
    }

    DeleteFileW(RotatedPath(kKeepRotated).c_str());
    for (int i = kKeepRotated - 1; i >= 1; --i) {
        MoveFileExW(RotatedPath(i).c_str(), RotatedPath(i + 1).c_str(), MOVEFILE_REPLACE_EXISTING);
    }
    MoveFileExW(path.c_str(), RotatedPath(1).c_str(), MOVEFILE_REPLACE_EXISTING);
}

const wchar_t* LevelTag(LogLevel level) {
    switch (level) {
    case LogLevel::Error:
        return L"ERR ";
    case LogLevel::Info:
    default:
        return L"INF ";
    }
}

} // namespace

void LogInit(const wchar_t* appName) {
    std::lock_guard<std::mutex> lock(g_mutex);
    if (appName && appName[0] != L'\0') {
        g_appName = appName;
    }
}

void LogWrite(LogLevel level, const std::wstring& text) {
    std::lock_guard<std::mutex> lock(g_mutex);

    SYSTEMTIME now{};
    GetLocalTime(&now);
    wchar_t prefix[80] = {};
    swprintf(prefix, 80, L"%04u-%02u-%02u %02u:%02u:%02u %s",
             now.wYear, now.wMonth, now.wDay,
             now.wHour, now.wMinute, now.wSecond,
             LevelTag(level));

    const std::string line = WideToUtf8(std::wstring(prefix) + text + L"\r\n");
    const std::wstring path = LogFilePath();
    RotateIfNeeded(path);

    HANDLE file = CreateFileW(
        path.c_str(), FILE_APPEND_DATA,
        FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr,
        OPEN_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (file != INVALID_HANDLE_VALUE) {
        DWORD written = 0;
        WriteFile(file, line.data(), static_cast<DWORD>(line.size()), &written, nullptr);
        CloseHandle(file);
    }

    OutputDebugStringW(prefix);
    OutputDebugStringW(text.c_str());
    OutputDebugStringW(L"\n");
}

void LogLine(const std::wstring& text) {
    LogWrite(LogLevel::Info, text);
}

void LogInfo(const std::wstring& text) {
    LogWrite(LogLevel::Info, text);
}

void LogError(const std::wstring& text) {
    LogWrite(LogLevel::Error, text);
}
