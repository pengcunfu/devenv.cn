#pragma once

#include <windows.h>

#include "wxaudio/Lyrics.h"

class DesktopLyricsWindow {
public:
    DesktopLyricsWindow();
    ~DesktopLyricsWindow();

    DesktopLyricsWindow(const DesktopLyricsWindow&) = delete;
    DesktopLyricsWindow& operator=(const DesktopLyricsWindow&) = delete;

    bool Create(HINSTANCE instance);
    void Destroy();
    void Show();
    void Hide();
    bool IsVisible() const;

    void SetLyrics(const Lyrics& lyrics);
    void SetPositionMs(long long positionMs);
    void SetLocked(bool locked);
    bool Locked() const { return locked_; }

    void MoveTo(int x, int y);
    RECT GetRect() const;
    void ResetPosition();

private:
    static LRESULT CALLBACK WndProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam);
    LRESULT HandleMessage(UINT message, WPARAM wParam, LPARAM lParam);

    void CreateFonts();
    void DeleteFonts();
    void Paint(HDC dc, const RECT& client);
    void ShowMenu(POINT screenPoint);
    void EnsureOnScreen();

    HINSTANCE instance_ = nullptr;
    HWND window_ = nullptr;
    HFONT currentFont_ = nullptr;
    HFONT nextFont_ = nullptr;
    int dpi_ = 96;
    Lyrics lyrics_;
    int currentIndex_ = -1;
    bool locked_ = false;
    bool dragging_ = false;
    POINT dragOffset_{};
};
