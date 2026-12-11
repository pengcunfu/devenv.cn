#pragma once

#include <windows.h>

#include <string>

#include "wxui/Theme.h"

namespace wxui {

class PlaceholderWindow {
public:
    PlaceholderWindow(std::wstring title, std::wstring message);
    ~PlaceholderWindow();

    bool Create(HINSTANCE instance);
    void Show(int command);
    HWND Hwnd() const { return window_; }
    static const wchar_t* ClassName();

private:
    static LRESULT CALLBACK WndProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam);
    LRESULT HandleMessage(UINT message, WPARAM wParam, LPARAM lParam);
    void CreateFonts();
    void DeleteFonts();
    void Paint(HDC dc, const RECT& client);

    HINSTANCE instance_ = nullptr;
    HWND window_ = nullptr;
    std::wstring title_;
    std::wstring message_;
    HFONT titleFont_ = nullptr;
    HFONT bodyFont_ = nullptr;
    int dpi_ = 96;
    Theme theme_{};
};

} // namespace wxui
