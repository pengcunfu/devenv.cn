#pragma once

#include <windows.h>

namespace wxcore {

// Shared window position / size / showCmd persistence under a registry key
// such as L"Software\\WxImage\\Viewer". Values use DWORD names:
// WindowX, WindowY, WindowW, WindowH, ShowCmd.
struct WindowPlacementState {
    RECT windowRect{};
    bool hasWindowRect = false;
    int showCmd = SW_SHOWNORMAL;
};

bool IsRectOnAnyMonitor(const RECT& rect);
bool LoadWindowPlacement(const wchar_t* registryKey, WindowPlacementState* state);
void SaveWindowPlacement(const wchar_t* registryKey, HWND window);

} // namespace wxcore
