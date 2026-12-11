#pragma once

#include <windows.h>

namespace wxui {

int GetDpi(HWND window);
int Scale(int value, int dpi);

} // namespace wxui
