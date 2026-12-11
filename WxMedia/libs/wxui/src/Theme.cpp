#include "wxui/Theme.h"

namespace {

bool SystemUsesDarkTheme() {
    DWORD value = 1;
    DWORD size = sizeof(value);
    if (RegGetValueW(
            HKEY_CURRENT_USER,
            L"Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize",
            L"AppsUseLightTheme",
            RRF_RT_REG_DWORD,
            nullptr,
            &value,
            &size) != ERROR_SUCCESS) {
        return false;
    }
    return value == 0;
}

bool SystemUsesHighContrast() {
    HIGHCONTRASTW contrast{};
    contrast.cbSize = sizeof(contrast);
    if (!SystemParametersInfoW(SPI_GETHIGHCONTRAST, sizeof(contrast), &contrast, 0)) {
        return false;
    }
    return (contrast.dwFlags & HCF_HIGHCONTRASTON) != 0;
}

} // namespace

namespace wxui {

Theme DetectTheme() {
    Theme theme;
    if (SystemUsesHighContrast()) {
        theme.background = GetSysColor(COLOR_WINDOW);
        theme.text = GetSysColor(COLOR_WINDOWTEXT);
        theme.secondary = GetSysColor(COLOR_GRAYTEXT);
        theme.separator = GetSysColor(COLOR_3DSHADOW);
        theme.hover = GetSysColor(COLOR_3DFACE);
        theme.pressed = GetSysColor(COLOR_3DSHADOW);
        theme.accent = GetSysColor(COLOR_HIGHLIGHT);
        theme.disabled = GetSysColor(COLOR_GRAYTEXT);
        theme.coverBackground = GetSysColor(COLOR_3DFACE);
        theme.coverForeground = GetSysColor(COLOR_WINDOWTEXT);
        theme.highContrast = true;
        return theme;
    }

    theme.dark = SystemUsesDarkTheme();
    if (theme.dark) {
        theme.background = RGB(32, 32, 32);
        theme.text = RGB(255, 255, 255);
        theme.secondary = RGB(160, 160, 160);
        theme.separator = RGB(58, 58, 58);
        theme.hover = RGB(45, 45, 45);
        theme.pressed = RGB(56, 56, 56);
        theme.accent = RGB(76, 194, 255);
        theme.disabled = RGB(120, 120, 120);
        theme.coverBackground = RGB(55, 55, 55);
        theme.coverForeground = RGB(200, 200, 200);
    }
    return theme;
}

} // namespace wxui
