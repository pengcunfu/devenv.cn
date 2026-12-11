#include "wxui/PlaceholderWindow.h"

#include "wxui/Dpi.h"
#include "wxui/Theme.h"

namespace wxui {

namespace {

constexpr int kMenuExit = 5001;
constexpr int kMenuAbout = 5002;

} // namespace

PlaceholderWindow::PlaceholderWindow(std::wstring title, std::wstring message)
    : title_(std::move(title)), message_(std::move(message)) {
}

PlaceholderWindow::~PlaceholderWindow() {
    DeleteFonts();
}

const wchar_t* PlaceholderWindow::ClassName() {
    return L"WxPlaceholderWindow";
}

bool PlaceholderWindow::Create(HINSTANCE instance) {
    instance_ = instance;
    dpi_ = GetDpi(nullptr);
    CreateFonts();
    theme_ = DetectTheme();

    WNDCLASSEXW wc{};
    wc.cbSize = sizeof(wc);
    wc.style = CS_HREDRAW | CS_VREDRAW;
    wc.lpfnWndProc = WndProc;
    wc.hInstance = instance;
    wc.hCursor = LoadCursorW(nullptr, IDC_ARROW);
    wc.hbrBackground = nullptr;
    wc.lpszClassName = ClassName();
    RegisterClassExW(&wc);

    HMENU menu = CreateMenu();
    HMENU fileMenu = CreatePopupMenu();
    AppendMenuW(fileMenu, MF_STRING, kMenuExit, L"退出(&X)\tAlt+F4");
    AppendMenuW(menu, MF_POPUP, reinterpret_cast<UINT_PTR>(fileMenu), L"文件(&F)");
    HMENU helpMenu = CreatePopupMenu();
    AppendMenuW(helpMenu, MF_STRING, kMenuAbout, L"关于(&A)...");
    AppendMenuW(menu, MF_POPUP, reinterpret_cast<UINT_PTR>(helpMenu), L"帮助(&H)");

    window_ = CreateWindowExW(
        0,
        ClassName(),
        title_.c_str(),
        WS_OVERLAPPEDWINDOW,
        CW_USEDEFAULT, CW_USEDEFAULT,
        Scale(640, dpi_), Scale(400, dpi_),
        nullptr, menu, instance, this);
    return window_ != nullptr;
}

void PlaceholderWindow::Show(int command) {
    if (window_) {
        ShowWindow(window_, command);
        UpdateWindow(window_);
    }
}

void PlaceholderWindow::CreateFonts() {
    DeleteFonts();
    titleFont_ = CreateFontW(
        -MulDiv(16, dpi_, 72), 0, 0, 0, FW_SEMIBOLD, FALSE, FALSE, FALSE,
        DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS,
        CLEARTYPE_QUALITY, DEFAULT_PITCH, L"Segoe UI");
    bodyFont_ = CreateFontW(
        -MulDiv(10, dpi_, 72), 0, 0, 0, FW_NORMAL, FALSE, FALSE, FALSE,
        DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS,
        CLEARTYPE_QUALITY, DEFAULT_PITCH, L"Segoe UI");
}

void PlaceholderWindow::DeleteFonts() {
    if (titleFont_) {
        DeleteObject(titleFont_);
        titleFont_ = nullptr;
    }
    if (bodyFont_) {
        DeleteObject(bodyFont_);
        bodyFont_ = nullptr;
    }
}

void PlaceholderWindow::Paint(HDC dc, const RECT& client) {
    HBRUSH background = CreateSolidBrush(theme_.background);
    FillRect(dc, &client, background);
    DeleteObject(background);

    SetBkMode(dc, TRANSPARENT);
    RECT titleRect = client;
    titleRect.top = client.top + (client.bottom - client.top) / 3;
    titleRect.bottom = titleRect.top + Scale(40, dpi_);
    SetTextColor(dc, theme_.text);
    HGDIOBJ oldFont = titleFont_ ? SelectObject(dc, titleFont_) : nullptr;
    DrawTextW(dc, title_.c_str(), static_cast<int>(title_.size()), &titleRect,
              DT_CENTER | DT_VCENTER | DT_SINGLELINE | DT_NOPREFIX | DT_END_ELLIPSIS);
    if (oldFont) {
        SelectObject(dc, oldFont);
    }

    RECT bodyRect = client;
    bodyRect.top = titleRect.bottom;
    bodyRect.bottom = bodyRect.top + Scale(60, dpi_);
    SetTextColor(dc, theme_.secondary);
    oldFont = bodyFont_ ? SelectObject(dc, bodyFont_) : nullptr;
    DrawTextW(dc, message_.c_str(), static_cast<int>(message_.size()), &bodyRect,
              DT_CENTER | DT_TOP | DT_WORDBREAK | DT_NOPREFIX);
    if (oldFont) {
        SelectObject(dc, oldFont);
    }
}

LRESULT CALLBACK PlaceholderWindow::WndProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam) {
    PlaceholderWindow* self = reinterpret_cast<PlaceholderWindow*>(GetWindowLongPtrW(window, GWLP_USERDATA));
    if (message == WM_NCCREATE) {
        auto* create = reinterpret_cast<CREATESTRUCTW*>(lParam);
        self = static_cast<PlaceholderWindow*>(create->lpCreateParams);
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

LRESULT PlaceholderWindow::HandleMessage(UINT message, WPARAM wParam, LPARAM lParam) {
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

    case WM_COMMAND:
        switch (LOWORD(wParam)) {
        case kMenuExit:
            SendMessageW(window_, WM_CLOSE, 0, 0);
            return 0;
        case kMenuAbout:
            MessageBoxW(window_, message_.c_str(), title_.c_str(), MB_OK | MB_ICONINFORMATION);
            return 0;
        default:
            break;
        }
        break;

    case WM_DPICHANGED: {
        const int newDpi = static_cast<int>(HIWORD(wParam));
        const bool changed = newDpi != dpi_;
        dpi_ = newDpi;
        CreateFonts();
        const RECT* suggested = reinterpret_cast<const RECT*>(lParam);
        if (changed && suggested) {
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

    case WM_SETTINGCHANGE:
        theme_ = DetectTheme();
        InvalidateRect(window_, nullptr, TRUE);
        return 0;

    case WM_CLOSE:
        DestroyWindow(window_);
        return 0;

    case WM_DESTROY:
        PostQuitMessage(0);
        return 0;

    case WM_NCDESTROY:
        SetWindowLongPtrW(window_, GWLP_USERDATA, 0);
        return DefWindowProcW(window_, message, wParam, lParam);

    default:
        break;
    }
    return DefWindowProcW(window_, message, wParam, lParam);
}

} // namespace wxui
