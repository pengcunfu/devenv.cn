#include "wxcore/WindowPlacement.h"

namespace {

bool ReadDword(HKEY key, const wchar_t* name, DWORD* value) {
    DWORD type = 0;
    DWORD size = sizeof(DWORD);
    return RegQueryValueExW(key, name, nullptr, &type, reinterpret_cast<LPBYTE>(value), &size) == ERROR_SUCCESS &&
           type == REG_DWORD;
}

void WriteDword(HKEY key, const wchar_t* name, DWORD value) {
    RegSetValueExW(key, name, 0, REG_DWORD, reinterpret_cast<const BYTE*>(&value), sizeof(value));
}

} // namespace

namespace wxcore {

bool IsRectOnAnyMonitor(const RECT& rect) {
    HMONITOR monitor = MonitorFromRect(&rect, MONITOR_DEFAULTTONULL);
    if (!monitor) {
        return false;
    }
    MONITORINFO info{};
    info.cbSize = sizeof(info);
    if (!GetMonitorInfoW(monitor, &info)) {
        return false;
    }
    RECT intersection{};
    return IntersectRect(&intersection, &rect, &info.rcWork) != FALSE;
}

bool LoadWindowPlacement(const wchar_t* registryKey, WindowPlacementState* state) {
    if (!registryKey || !state) {
        return false;
    }
    HKEY key = nullptr;
    if (RegOpenKeyExW(HKEY_CURRENT_USER, registryKey, 0, KEY_READ, &key) != ERROR_SUCCESS) {
        return false;
    }

    DWORD x = 0;
    DWORD y = 0;
    DWORD w = 0;
    DWORD h = 0;
    if (ReadDword(key, L"WindowX", &x) &&
        ReadDword(key, L"WindowY", &y) &&
        ReadDword(key, L"WindowW", &w) &&
        ReadDword(key, L"WindowH", &h) &&
        w > 200 && h > 120) {
        RECT rect{
            static_cast<LONG>(x),
            static_cast<LONG>(y),
            static_cast<LONG>(x + w),
            static_cast<LONG>(y + h)};
        if (IsRectOnAnyMonitor(rect)) {
            state->windowRect = rect;
            state->hasWindowRect = true;
        }
    }

    DWORD showCmd = 0;
    if (ReadDword(key, L"ShowCmd", &showCmd)) {
        state->showCmd = static_cast<int>(showCmd);
    }
    RegCloseKey(key);
    return true;
}

void SaveWindowPlacement(const wchar_t* registryKey, HWND window) {
    if (!registryKey || !window) {
        return;
    }
    HKEY key = nullptr;
    if (RegCreateKeyExW(HKEY_CURRENT_USER, registryKey, 0, nullptr, 0, KEY_WRITE, nullptr, &key, nullptr) != ERROR_SUCCESS) {
        return;
    }

    WINDOWPLACEMENT placement{};
    placement.length = sizeof(placement);
    if (GetWindowPlacement(window, &placement)) {
        const RECT rect = placement.rcNormalPosition;
        WriteDword(key, L"WindowX", static_cast<DWORD>(rect.left));
        WriteDword(key, L"WindowY", static_cast<DWORD>(rect.top));
        WriteDword(key, L"WindowW", static_cast<DWORD>(rect.right - rect.left));
        WriteDword(key, L"WindowH", static_cast<DWORD>(rect.bottom - rect.top));
        const DWORD showCmd = placement.showCmd == SW_SHOWMINIMIZED
            ? SW_SHOWNORMAL
            : static_cast<DWORD>(placement.showCmd);
        WriteDword(key, L"ShowCmd", showCmd);
    }
    RegCloseKey(key);
}

} // namespace wxcore
