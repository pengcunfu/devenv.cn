#pragma once

#include <windows.h>

namespace wxui {

struct Theme {
    COLORREF background = RGB(255, 255, 255);
    COLORREF text = RGB(26, 26, 26);
    COLORREF secondary = RGB(107, 107, 107);
    COLORREF separator = RGB(229, 229, 229);
    COLORREF hover = RGB(242, 242, 242);
    COLORREF pressed = RGB(229, 229, 229);
    COLORREF accent = RGB(0, 103, 192);
    COLORREF disabled = RGB(160, 160, 160);
    COLORREF coverBackground = RGB(240, 240, 240);
    COLORREF coverForeground = RGB(90, 90, 90);
    bool dark = false;
    bool highContrast = false;
};

Theme DetectTheme();

} // namespace wxui
