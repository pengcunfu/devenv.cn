#include "DesktopLyricsWindow.h"

#include <windowsx.h>

#include <algorithm>
#include <string>

#include "resource.h"
#include "wxcore/Log.h"

namespace {

constexpr wchar_t kClassName[] = L"WxMusicDesktopLyrics";

} // namespace

DesktopLyricsWindow::DesktopLyricsWindow() = default;

DesktopLyricsWindow::~DesktopLyricsWindow() {
    Destroy();
    DeleteFonts();
}

bool DesktopLyricsWindow::Create(HINSTANCE instance) {
    if (window_) {
        return true;
    }
    instance_ = instance;

    WNDCLASSEXW wc{};
    wc.cbSize = sizeof(wc);
    wc.style = CS_HREDRAW | CS_VREDRAW;
    wc.lpfnWndProc = WndProc;
    wc.hInstance = instance;
    wc.hCursor = LoadCursorW(nullptr, IDC_ARROW);
    wc.hbrBackground = nullptr;
    wc.lpszClassName = kClassName;
    RegisterClassExW(&wc);

    const int width = 560;
    const int height = 80;
    window_ = CreateWindowExW(
        WS_EX_LAYERED | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE,
        kClassName,
        L"WxMusic 桌面歌词",
        WS_POPUP,
        0, 0, width, height,
        nullptr, nullptr, instance, this);
    if (!window_) {
        LogLine(L"DesktopLyricsWindow create failed");
        return false;
    }

    SetLayeredWindowAttributes(window_, 0, 230, LWA_ALPHA);
    dpi_ = static_cast<int>(GetDpiForWindow(window_));
    if (dpi_ <= 0) {
        dpi_ = 96;
    }
    SetWindowPos(
        window_, nullptr, 0, 0,
        MulDiv(width, dpi_, 96), MulDiv(height, dpi_, 96),
        SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE);
    CreateFonts();
    ResetPosition();
    LogLine(L"DesktopLyricsWindow created hwnd=" + std::to_wstring(reinterpret_cast<ULONG_PTR>(window_)));
    return true;
}

void DesktopLyricsWindow::Destroy() {
    if (window_) {
        DestroyWindow(window_);
        window_ = nullptr;
    }
    DeleteFonts();
}

void DesktopLyricsWindow::Show() {
    if (!window_) {
        return;
    }
    EnsureOnScreen();
    ShowWindow(window_, SW_SHOWNOACTIVATE);
    SetWindowPos(
        window_, HWND_TOPMOST, 0, 0, 0, 0,
        SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
    InvalidateRect(window_, nullptr, TRUE);
}

void DesktopLyricsWindow::Hide() {
    if (window_) {
        ShowWindow(window_, SW_HIDE);
    }
}

bool DesktopLyricsWindow::IsVisible() const {
    return window_ && IsWindowVisible(window_);
}

void DesktopLyricsWindow::SetLyrics(const Lyrics& lyrics) {
    lyrics_ = lyrics;
    currentIndex_ = -1;
    if (window_) {
        InvalidateRect(window_, nullptr, TRUE);
    }
}

void DesktopLyricsWindow::SetPositionMs(long long positionMs) {
    const int index = FindLyricIndex(lyrics_, positionMs);
    if (index != currentIndex_) {
        currentIndex_ = index;
        if (window_ && IsWindowVisible(window_)) {
            InvalidateRect(window_, nullptr, FALSE);
        }
    }
}

void DesktopLyricsWindow::SetLocked(bool locked) {
    locked_ = locked;
    dragging_ = false;
}

void DesktopLyricsWindow::MoveTo(int x, int y) {
    if (!window_) {
        return;
    }
    SetWindowPos(
        window_, nullptr, x, y, 0, 0,
        SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
}

RECT DesktopLyricsWindow::GetRect() const {
    RECT rect{};
    if (window_) {
        GetWindowRect(window_, &rect);
    }
    return rect;
}

void DesktopLyricsWindow::ResetPosition() {
    if (!window_) {
        return;
    }
    RECT rect{};
    GetWindowRect(window_, &rect);
    const int width = rect.right - rect.left;
    HMONITOR monitor = MonitorFromWindow(window_, MONITOR_DEFAULTTONEAREST);
    MONITORINFO info{};
    info.cbSize = sizeof(info);
    if (!GetMonitorInfoW(monitor, &info)) {
        return;
    }
    const int x = info.rcWork.left + (info.rcWork.right - info.rcWork.left - width) / 2;
    const int y = info.rcWork.top + (info.rcWork.bottom - info.rcWork.top) / 8;
    MoveTo(x, y);
}

void DesktopLyricsWindow::EnsureOnScreen() {
    if (!window_) {
        return;
    }
    RECT rect{};
    GetWindowRect(window_, &rect);
    if (!MonitorFromRect(&rect, MONITOR_DEFAULTTONULL)) {
        ResetPosition();
    }
}

void DesktopLyricsWindow::CreateFonts() {
    DeleteFonts();
    const int currentHeight = -MulDiv(22, dpi_, 72);
    const int nextHeight = -MulDiv(13, dpi_, 72);
    currentFont_ = CreateFontW(
        currentHeight, 0, 0, 0, FW_SEMIBOLD, FALSE, FALSE, FALSE,
        DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS,
        CLEARTYPE_QUALITY, DEFAULT_PITCH, L"Segoe UI");
    nextFont_ = CreateFontW(
        nextHeight, 0, 0, 0, FW_NORMAL, FALSE, FALSE, FALSE,
        DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS,
        CLEARTYPE_QUALITY, DEFAULT_PITCH, L"Segoe UI");
}

void DesktopLyricsWindow::DeleteFonts() {
    if (currentFont_) {
        DeleteObject(currentFont_);
        currentFont_ = nullptr;
    }
    if (nextFont_) {
        DeleteObject(nextFont_);
        nextFont_ = nullptr;
    }
}

void DesktopLyricsWindow::Paint(HDC dc, const RECT& client) {
    HBRUSH background = CreateSolidBrush(RGB(20, 20, 20));
    FillRect(dc, &client, background);
    DeleteObject(background);

    std::wstring current = L"暂无歌词";
    std::wstring next;
    if (!lyrics_.Empty()) {
        int index = currentIndex_;
        if (index < 0) {
            index = 0;
        }
        if (index < static_cast<int>(lyrics_.lines.size())) {
            current = lyrics_.lines[static_cast<size_t>(index)].text;
            const size_t nextIndex = static_cast<size_t>(index) + 1;
            if (nextIndex < lyrics_.lines.size()) {
                next = lyrics_.lines[nextIndex].text;
            }
        }
    }

    SetBkMode(dc, TRANSPARENT);
    RECT currentRect = client;
    currentRect.bottom = client.top + (client.bottom - client.top) * 62 / 100;
    RECT nextRect = client;
    nextRect.top = currentRect.bottom;

    auto drawCentered = [&](const std::wstring& text, const RECT& rect, HFONT font, COLORREF color, int offsetX, int offsetY) {
        if (text.empty()) {
            return;
        }
        HGDIOBJ oldFont = font ? SelectObject(dc, font) : nullptr;
        SetTextColor(dc, color);
        RECT target = rect;
        target.left += offsetX;
        target.top += offsetY;
        target.right += offsetX;
        target.bottom += offsetY;
        DrawTextW(
            dc, text.c_str(), static_cast<int>(text.size()), &target,
            DT_CENTER | DT_VCENTER | DT_SINGLELINE | DT_END_ELLIPSIS | DT_NOPREFIX);
        if (oldFont) {
            SelectObject(dc, oldFont);
        }
    };

    drawCentered(current, currentRect, currentFont_, RGB(0, 0, 0), 1, 1);
    drawCentered(current, currentRect, currentFont_, RGB(255, 255, 255), 0, 0);
    drawCentered(next, nextRect, nextFont_, RGB(0, 0, 0), 1, 1);
    drawCentered(next, nextRect, nextFont_, RGB(185, 185, 185), 0, 0);
}

void DesktopLyricsWindow::ShowMenu(POINT screenPoint) {
    HMENU menu = CreatePopupMenu();
    AppendMenuW(menu, MF_STRING | (locked_ ? MF_CHECKED : MF_UNCHECKED), IDM_LYRICS_LOCK, L"锁定位置");
    AppendMenuW(menu, MF_STRING, IDM_LYRICS_RESET, L"重置位置");
    AppendMenuW(menu, MF_SEPARATOR, 0, nullptr);
    AppendMenuW(menu, MF_STRING, IDM_LYRICS_HIDE, L"隐藏歌词");

    SetForegroundWindow(window_);
    const int command = TrackPopupMenu(
        menu, TPM_RETURNCMD | TPM_RIGHTBUTTON,
        screenPoint.x, screenPoint.y, 0, window_, nullptr);
    PostMessageW(window_, WM_NULL, 0, 0);
    DestroyMenu(menu);

    switch (command) {
    case IDM_LYRICS_LOCK:
        locked_ = !locked_;
        dragging_ = false;
        break;
    case IDM_LYRICS_RESET:
        ResetPosition();
        break;
    case IDM_LYRICS_HIDE:
        Hide();
        break;
    default:
        break;
    }
}

LRESULT CALLBACK DesktopLyricsWindow::WndProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam) {
    DesktopLyricsWindow* self = reinterpret_cast<DesktopLyricsWindow*>(GetWindowLongPtrW(window, GWLP_USERDATA));
    if (message == WM_NCCREATE) {
        auto* create = reinterpret_cast<CREATESTRUCTW*>(lParam);
        self = static_cast<DesktopLyricsWindow*>(create->lpCreateParams);
        SetWindowLongPtrW(window, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(self));
        if (self) {
            self->window_ = window;
        }
    }
    if (self) {
        return self->HandleMessage(message, wParam, lParam);
    }
    return DefWindowProcW(window, message, wParam, lParam);
}

LRESULT DesktopLyricsWindow::HandleMessage(UINT message, WPARAM wParam, LPARAM lParam) {
    switch (message) {
    case WM_PAINT: {
        PAINTSTRUCT paint{};
        HDC dc = BeginPaint(window_, &paint);
        RECT client{};
        GetClientRect(window_, &client);
        Paint(dc, client);
        EndPaint(window_, &paint);
        return 0;
    }

    case WM_ERASEBKGND:
        return 1;

    case WM_LBUTTONDOWN:
        if (!locked_) {
            dragging_ = true;
            POINT cursor{};
            GetCursorPos(&cursor);
            RECT rect{};
            GetWindowRect(window_, &rect);
            dragOffset_.x = cursor.x - rect.left;
            dragOffset_.y = cursor.y - rect.top;
            SetCapture(window_);
        }
        return 0;

    case WM_MOUSEMOVE:
        if (dragging_) {
            POINT cursor{};
            GetCursorPos(&cursor);
            MoveTo(cursor.x - dragOffset_.x, cursor.y - dragOffset_.y);
        }
        return 0;

    case WM_LBUTTONUP:
        if (dragging_) {
            dragging_ = false;
            ReleaseCapture();
        }
        return 0;

    case WM_RBUTTONUP: {
        POINT point{GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam)};
        ClientToScreen(window_, &point);
        ShowMenu(point);
        return 0;
    }

    case WM_DPICHANGED: {
        dpi_ = static_cast<int>(HIWORD(wParam));
        CreateFonts();
        const RECT* suggested = reinterpret_cast<const RECT*>(lParam);
        if (suggested) {
            SetWindowPos(
                window_, nullptr,
                suggested->left, suggested->top,
                suggested->right - suggested->left,
                suggested->bottom - suggested->top,
                SWP_NOZORDER | SWP_NOACTIVATE);
        }
        InvalidateRect(window_, nullptr, TRUE);
        return 0;
    }

    case WM_DISPLAYCHANGE:
        EnsureOnScreen();
        return 0;

    case WM_CLOSE:
        Hide();
        return 0;

    case WM_NCDESTROY:
        SetWindowLongPtrW(window_, GWLP_USERDATA, 0);
        return DefWindowProcW(window_, message, wParam, lParam);

    default:
        break;
    }
    return DefWindowProcW(window_, message, wParam, lParam);
}
