#include "wxui/Dpi.h"

namespace wxui {

int GetDpi(HWND window) {
    if (window) {
        const UINT dpi = GetDpiForWindow(window);
        if (dpi != 0) {
            return static_cast<int>(dpi);
        }
    }
    HDC screen = GetDC(nullptr);
    const int dpi = screen ? GetDeviceCaps(screen, LOGPIXELSX) : 96;
    if (screen) {
        ReleaseDC(nullptr, screen);
    }
    return dpi > 0 ? dpi : 96;
}

int Scale(int value, int dpi) {
    return MulDiv(value, dpi, 96);
}

} // namespace wxui
