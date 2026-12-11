#include "app_ui.h"

#include "core/wifi_scanner.h"
#include "core/win_util.h"

#include <commctrl.h>   // ListView / StatusBar / TaskDialog
#include <commdlg.h>    // GetSaveFileNameW
#include <shellapi.h>   // ShellExecuteW (via win_util)
#include <wincodec.h>   // WIC PNG encoding
#include <objbase.h>    // COM
#include <windowsx.h>   // GET_X_LPARAM / GET_Y_LPARAM

#include <algorithm>
#include <cstdint>
#include <cstring>
#include <fstream>
#include <string>
#include <utility>
#include <vector>

// Win10 PrintWindow flag (capture themed content). May be missing on older
// headers.
#ifndef PW_RENDERFULLCONTENT
#define PW_RENDERFULLCONTENT 0x00000002
#endif

namespace {

// Logical (96 dpi) layout, matching the previous ImGui version so the window
// looks identical. Client area is fixed at 450 x 650 logical px.
constexpr int kClientW   = 450;
constexpr int kClientH   = 650;
constexpr int kPad       = 15;
constexpr int kBtnH      = 40;
constexpr int kBtnGap    = 8;
constexpr int kTableTop  = kPad + 50;    // 65
constexpr int kTableH    = 560;          // extends down to the status bar
constexpr int kStatusTop = kPad + 615;   // 630
constexpr int kStatusH   = 20;

constexpr int kColIndexW = 52;           // "序号"
constexpr int kColNameW  = 172;          // "WiFi名称"

constexpr COLORREF kStatusBg   = RGB(0xF0, 0xF0, 0xF0);

inline int Scale(int logical, int dpi) { return MulDiv(logical, dpi, 96); }

// ---- WIC PNG encoder (carried over verbatim from the previous version) ----
bool SavePngViaWic(const std::wstring& path, const uint8_t* data,
                   UINT width, UINT height, UINT stride) {
    IWICImagingFactory* factory = nullptr;
    if (FAILED(CoCreateInstance(
            CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER,
            IID_PPV_ARGS(&factory)))) {
        return false;
    }

    IWICStream* stream = nullptr;
    if (FAILED(factory->CreateStream(&stream))) {
        factory->Release();
        return false;
    }
    if (FAILED(stream->InitializeFromFilename(path.c_str(), GENERIC_WRITE))) {
        stream->Release();
        factory->Release();
        return false;
    }

    IWICBitmapEncoder* encoder = nullptr;
    if (FAILED(factory->CreateEncoder(GUID_ContainerFormatPng, nullptr, &encoder))) {
        stream->Release();
        factory->Release();
        return false;
    }
    if (FAILED(encoder->Initialize(stream, WICBitmapEncoderNoCache))) {
        encoder->Release();
        stream->Release();
        factory->Release();
        return false;
    }

    IWICBitmapFrameEncode* frame = nullptr;
    if (FAILED(encoder->CreateNewFrame(&frame, nullptr)) ||
        FAILED(frame->Initialize(nullptr)) ||
        FAILED(frame->SetSize(width, height))) {
        if (frame) frame->Release();
        encoder->Release();
        stream->Release();
        factory->Release();
        return false;
    }

    WICPixelFormatGUID format = GUID_WICPixelFormat32bppBGRA;
    if (FAILED(frame->SetPixelFormat(&format)) ||
        FAILED(frame->WritePixels(
            height, stride, stride * height, const_cast<BYTE*>(data))) ||
        FAILED(frame->Commit()) ||
        FAILED(encoder->Commit())) {
        frame->Release();
        encoder->Release();
        stream->Release();
        factory->Release();
        return false;
    }

    frame->Release();
    encoder->Release();
    stream->Release();
    factory->Release();
    return true;
}

}  // namespace

// ---------------------------------------------------------------------------
// Lifecycle
// ---------------------------------------------------------------------------

AppUI::AppUI() = default;

AppUI::~AppUI() {
    if (scan_thread_.joinable()) scan_thread_.join();
    if (font_) { DeleteObject(font_); font_ = nullptr; }
    if (IsWindow(hwnd_)) DestroyWindow(hwnd_);
    hwnd_ = nullptr;
    if (hinstance_) UnregisterClassW(L"WiFiPasswordViewerWindow", hinstance_);
    CoUninitialize();
}

bool AppUI::Initialize(HINSTANCE hInstance) {
    CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    hinstance_ = hInstance;

    INITCOMMONCONTROLSEX icc{};
    icc.dwSize = sizeof(icc);
    icc.dwICC = ICC_STANDARD_CLASSES | ICC_LISTVIEW_CLASSES | ICC_BAR_CLASSES;
    InitCommonControlsEx(&icc);

    RegisterWindowClass(hInstance);
    if (!CreateMainWindow(hInstance)) return false;

    CreateChildControls(hInstance);

    font_ = CreateUiFont(dpi_);
    ApplyFontRecursive(hwnd_, font_);

    ListView_SetExtendedListViewStyleEx(list_,
        LVS_EX_FULLROWSELECT | LVS_EX_DOUBLEBUFFER | LVS_EX_GRIDLINES,
        LVS_EX_FULLROWSELECT | LVS_EX_DOUBLEBUFFER | LVS_EX_GRIDLINES);

    LayoutControls();

    SendMessageW(status_, SB_SETBKCOLOR, 0, static_cast<LPARAM>(kStatusBg));

    ShowWindow(hwnd_, SW_SHOW);
    UpdateWindow(hwnd_);

    StartScan();
    return true;
}

int AppUI::Run() {
    MSG msg;
    while (GetMessageW(&msg, nullptr, 0, 0) > 0) {
        TranslateMessage(&msg);
        DispatchMessageW(&msg);
    }
    if (scan_thread_.joinable()) scan_thread_.join();
    return 0;
}

// ---------------------------------------------------------------------------
// Window class / main window
// ---------------------------------------------------------------------------

void AppUI::RegisterWindowClass(HINSTANCE hInstance) {
    WNDCLASSEXW wc{};
    wc.cbSize = sizeof(wc);
    wc.lpfnWndProc = &AppUI::WndProc;
    wc.hInstance = hInstance;
    wc.hCursor = LoadCursorW(nullptr, IDC_ARROW);
    wc.hIcon = LoadIconW(hInstance, MAKEINTRESOURCEW(1));
    wc.hIconSm = LoadIconW(hInstance, MAKEINTRESOURCEW(1));
    wc.hbrBackground = GetSysColorBrush(COLOR_BTNFACE);
    wc.lpszClassName = L"WiFiPasswordViewerWindow";
    RegisterClassExW(&wc);
}

bool AppUI::CreateMainWindow(HINSTANCE hInstance) {
    dpi_ = DpiOf(nullptr);

    const DWORD style = WS_OVERLAPPED | WS_CAPTION | WS_SYSMENU | WS_MINIMIZEBOX;

    RECT rc{0, 0, Scale(kClientW, dpi_), Scale(kClientH, dpi_)};
    AdjustWindowRectExForDpi(&rc, style, FALSE, 0, static_cast<UINT>(dpi_));
    const int ww = rc.right - rc.left;
    const int wh = rc.bottom - rc.top;

    const int sw = GetSystemMetrics(SM_CXSCREEN);
    const int sh = GetSystemMetrics(SM_CYSCREEN);
    const int x = (sw - ww) / 2;
    const int y = std::max(0, (sh - wh) / 2 - 40);

    hwnd_ = CreateWindowExW(
        0, L"WiFiPasswordViewerWindow", L"查看本地WiFi密码 V0.2.1.0",
        style, x, y, ww, wh, nullptr, nullptr, hInstance, this);
    if (!hwnd_) return false;

    dpi_ = DpiOf(hwnd_);
    return true;
}

void AppUI::CreateChildControls(HINSTANCE hInstance) {
    btn_refresh_ = CreateWindowExW(0, L"BUTTON", L"刷新",
        WS_CHILD | WS_VISIBLE | WS_TABSTOP | BS_PUSHBUTTON,
        0, 0, 0, 0, hwnd_, reinterpret_cast<HMENU>(IDC_REFRESH), hInstance, nullptr);
    btn_export_ = CreateWindowExW(0, L"BUTTON", L"导出",
        WS_CHILD | WS_VISIBLE | WS_TABSTOP | BS_PUSHBUTTON,
        0, 0, 0, 0, hwnd_, reinterpret_cast<HMENU>(IDC_EXPORT), hInstance, nullptr);

    list_ = CreateWindowExW(0, WC_LISTVIEWW, L"",
        WS_CHILD | WS_VISIBLE | LVS_REPORT | LVS_SINGLESEL |
            LVS_SHOWSELALWAYS | LVS_NOSORTHEADER,
        0, 0, 0, 0, hwnd_, reinterpret_cast<HMENU>(IDC_LIST), hInstance, nullptr);

    status_ = CreateWindowExW(0, STATUSCLASSNAMEW, L"",
        WS_CHILD | WS_VISIBLE,
        0, 0, 0, 0, hwnd_, reinterpret_cast<HMENU>(IDC_STATUS), hInstance, nullptr);

    struct Column { const wchar_t* name; int fmt; };
    const Column cols[3] = {
        { L"序号", LVCFMT_RIGHT },
        { L"WiFi名称", LVCFMT_LEFT },
        { L"WiFi密码", LVCFMT_LEFT },
    };
    for (int i = 0; i < 3; ++i) {
        LVCOLUMNW col{};
        col.mask = LVCF_FMT | LVCF_TEXT | LVCF_SUBITEM;
        col.fmt = cols[i].fmt;
        col.iSubItem = i;
        col.pszText = const_cast<LPWSTR>(cols[i].name);
        ListView_InsertColumn(list_, i, &col);
    }
}

void AppUI::LayoutControls() {
    const int cw = Scale(kClientW, dpi_);
    const int pad = Scale(kPad, dpi_);
    const int content_w = cw - pad * 2;
    const int gap = Scale(kBtnGap, dpi_);
    const int btn_w = (content_w - gap) / 2;

    MoveWindow(btn_refresh_, pad, Scale(kPad, dpi_), btn_w, Scale(kBtnH, dpi_), TRUE);
    MoveWindow(btn_export_, pad + btn_w + gap, Scale(kPad, dpi_), btn_w, Scale(kBtnH, dpi_), TRUE);
    MoveWindow(list_, pad, Scale(kTableTop, dpi_), content_w, Scale(kTableH, dpi_), TRUE);
    MoveWindow(status_, 0, Scale(kStatusTop, dpi_), cw, Scale(kStatusH, dpi_), TRUE);

    ListView_SetColumnWidth(list_, 0, Scale(kColIndexW, dpi_));
    ListView_SetColumnWidth(list_, 1, Scale(kColNameW, dpi_));
    ListView_SetColumnWidth(list_, 2, content_w - Scale(kColIndexW, dpi_) - Scale(kColNameW, dpi_));
}

HFONT AppUI::CreateUiFont(int dpi) {
    LOGFONTW lf{};
    lf.lfHeight = -MulDiv(9, dpi, 72);   // 9 pt
    lf.lfWeight = FW_NORMAL;
    lf.lfCharSet = DEFAULT_CHARSET;
    lf.lfQuality = CLEARTYPE_QUALITY;
    const wchar_t kFace[] = L"Segoe UI";
    std::memcpy(lf.lfFaceName, kFace, sizeof(kFace));  // copies the null terminator
    HFONT f = CreateFontIndirectW(&lf);
    return f ? f : static_cast<HFONT>(GetStockObject(DEFAULT_GUI_FONT));
}

void AppUI::ApplyFontRecursive(HWND hwnd, HFONT font) {
    SendMessageW(hwnd, WM_SETFONT, reinterpret_cast<WPARAM>(font), TRUE);
    for (HWND child = FindWindowExW(hwnd, nullptr, nullptr, nullptr);
         child != nullptr;
         child = FindWindowExW(hwnd, child, nullptr, nullptr)) {
        ApplyFontRecursive(child, font);
    }
}

// ---------------------------------------------------------------------------
// DPI
// ---------------------------------------------------------------------------

int AppUI::DpiOf(HWND hwnd) const {
    if (hwnd) {
        const UINT d = GetDpiForWindow(hwnd);
        if (d) return static_cast<int>(d);
    }
    const UINT d = GetDpiForSystem();
    return d ? static_cast<int>(d) : 96;
}

void AppUI::HandleDpiChanged(UINT dpi, const RECT* suggested) {
    dpi_ = static_cast<int>(dpi);
    if (font_) { DeleteObject(font_); font_ = nullptr; }
    font_ = CreateUiFont(dpi_);
    ApplyFontRecursive(hwnd_, font_);
    LayoutControls();
    if (suggested) {
        SetWindowPos(hwnd_, nullptr, suggested->left, suggested->top,
            suggested->right - suggested->left,
            suggested->bottom - suggested->top,
            SWP_NOZORDER | SWP_NOACTIVATE);
    }
}

// ---------------------------------------------------------------------------
// Scan lifecycle
// ---------------------------------------------------------------------------

void AppUI::StartScan() {
    if (scanning_.exchange(true)) return;
    if (scan_thread_.joinable()) scan_thread_.join();
    {
        std::lock_guard<std::mutex> lock(data_mutex_);
        profiles_.clear();
        masked_.clear();
        last_error_.clear();
        last_scan_ok_ = false;
        export_message_.clear();
    }
    ListView_DeleteAllItems(list_);
    EnableWindow(btn_export_, FALSE);
    SetStatus(L"正在扫描 WiFi 配置文件...");

    scan_thread_ = std::thread([this] {
        std::vector<WifiProfile> result;
        std::string error;
        try {
            result = ScanWifiProfiles();
        } catch (const std::exception& e) {
            error = e.what();
        }
        {
            std::lock_guard<std::mutex> lock(data_mutex_);
            profiles_.swap(result);
            masked_.assign(profiles_.size(), 0);
            last_error_ = std::move(error);
            last_scan_ok_ = last_error_.empty();

            popup_pending_ = PopupKind::None;
            if (!last_scan_ok_) {
                popup_text_ = "获取 WiFi 信息失败:\n\n" + last_error_;
                popup_pending_ = PopupKind::Error;
            } else if (profiles_.empty()) {
                popup_text_ = "未找到任何 WiFi 配置文件";
                popup_pending_ = PopupKind::NoProfiles;
            } else if (!winutil::IsElevated()) {
                bool needs_admin = false;
                for (const WifiProfile& p : profiles_) {
                    if (p.needs_admin) { needs_admin = true; break; }
                }
                if (needs_admin) {
                    popup_text_ =
                        "部分 WiFi 配置文件需要管理员权限才能读取密码。\n"
                        "是否以管理员身份重新启动？";
                    popup_pending_ = PopupKind::AdminWarning;
                }
            }
        }
        scanning_.store(false);
        PostMessageW(hwnd_, WM_APP_SCAN_COMPLETE, 0, 0);
    });
}

void AppUI::OnScanComplete() {
    EnableWindow(btn_export_, !scanning_.load());
    RefillListView();
    SetStatus(ComposeStatus());
    ShowPendingPopup();

    if (screenshot_mode_) {
        screenshot_timer_ = SetTimer(hwnd_, 1, 120, nullptr);
    }
}

void AppUI::RefillListView() {
    SendMessageW(list_, WM_SETREDRAW, FALSE, 0);
    ListView_DeleteAllItems(list_);

    std::vector<WifiProfile> snap;
    std::vector<char> masked;
    {
        std::lock_guard<std::mutex> lk(data_mutex_);
        snap = profiles_;
        masked = masked_;
    }

    for (std::size_t i = 0; i < snap.size(); ++i) {
        const WifiProfile& p = snap[i];

        std::wstring idx = std::to_wstring(p.index);
        LVITEMW it{};
        it.mask = LVIF_TEXT;
        it.iItem = static_cast<int>(i);
        it.iSubItem = 0;
        it.pszText = idx.data();
        ListView_InsertItem(list_, &it);

        std::wstring name = winutil::Utf8ToWide(p.name);
        if (p.is_current) name += L" (当前连接)";
        ListView_SetItemText(list_, static_cast<int>(i), 1, name.data());

        const bool hidden = (i < masked.size() && masked[i] != 0);
        std::wstring col2 = hidden ? L"●●●●●●●●" : winutil::Utf8ToWide(p.password);
        ListView_SetItemText(list_, static_cast<int>(i), 2, col2.data());
    }

    SendMessageW(list_, WM_SETREDRAW, TRUE, 0);
    InvalidateRect(list_, nullptr, TRUE);
}

// ---------------------------------------------------------------------------
// List interaction
// ---------------------------------------------------------------------------

void AppUI::OnListDoubleClick() {
    const int row = ListView_GetNextItem(list_, -1, LVNI_SELECTED);
    if (row >= 0) CopyRowPassword(row);
}

void AppUI::OnListContextMenu(int screen_x, int screen_y) {
    // Locate the targeted row: mouse hit-test when invoked by click, the
    // current selection when invoked from the keyboard (coords are -1,-1).
    int row = -1;
    if (screen_x != -1) {
        POINT local{screen_x, screen_y};
        ScreenToClient(list_, &local);
        LVHITTESTINFO ht{};
        ht.pt = local;
        ListView_HitTest(list_, &ht);
        if (ht.flags & LVHT_ONITEM) row = ht.iItem;
    } else {
        row = ListView_GetNextItem(list_, -1, LVNI_SELECTED);
    }

    bool is_masked = false;
    {
        std::lock_guard<std::mutex> lk(data_mutex_);
        if (row >= 0 && row < static_cast<int>(masked_.size())) is_masked = masked_[row] != 0;
    }

    HMENU menu = CreatePopupMenu();
    AppendMenuW(menu, MF_STRING | (row >= 0 ? MF_ENABLED : MF_GRAYED), 1, L"复制密码");
    AppendMenuW(menu, MF_STRING | (row >= 0 ? MF_ENABLED : MF_GRAYED), 2,
        is_masked ? L"显示密码" : L"隐藏密码");

    int x = screen_x;
    int y = screen_y;
    if (screen_x == -1) {
        RECT rc;
        GetWindowRect(hwnd_, &rc);
        x = (rc.left + rc.right) / 2;
        y = (rc.top + rc.bottom) / 2;
    }

    const int cmd = static_cast<int>(TrackPopupMenuEx(menu,
        TPM_NONOTIFY | TPM_RETURNCMD | TPM_RIGHTBUTTON, x, y, hwnd_, nullptr));
    DestroyMenu(menu);

    if (row < 0) return;
    if (cmd == 1) CopyRowPassword(row);
    else if (cmd == 2) ToggleRowMask(row);
}

void AppUI::CopyRowPassword(int row) {
    std::string password;
    {
        std::lock_guard<std::mutex> lk(data_mutex_);
        if (row < 0 || row >= static_cast<int>(profiles_.size())) return;
        password = profiles_[row].password;
    }
    if (password.empty()) { SetStatus(L"该行无密码"); return; }
    const std::wstring wide = winutil::Utf8ToWide(password);

    if (!OpenClipboard(hwnd_)) { SetStatus(L"复制失败"); return; }
    EmptyClipboard();
    const SIZE_T bytes = (wide.size() + 1) * sizeof(wchar_t);
    HGLOBAL g = GlobalAlloc(GMEM_MOVEABLE, bytes);
    bool ok = false;
    if (g) {
        if (void* p = GlobalLock(g)) {
            std::memcpy(p, wide.c_str(), bytes);
            GlobalUnlock(g);
            ok = SetClipboardData(CF_UNICODETEXT, g) != nullptr;
        }
        if (!ok) GlobalFree(g);
    }
    CloseClipboard();
    SetStatus(ok ? L"已复制密码" : L"复制失败");
}

void AppUI::ToggleRowMask(int row) {
    bool hidden = false;
    std::string password;
    {
        std::lock_guard<std::mutex> lk(data_mutex_);
        if (row < 0 || row >= static_cast<int>(masked_.size())) return;
        masked_[row] = (masked_[row] == 0) ? 1 : 0;
        hidden = masked_[row] != 0;
        if (row < static_cast<int>(profiles_.size())) password = profiles_[row].password;
    }
    std::wstring col2 = hidden ? L"●●●●●●●●" : winutil::Utf8ToWide(password);
    ListView_SetItemText(list_, row, 2, col2.data());
}

// ---------------------------------------------------------------------------
// Popups
// ---------------------------------------------------------------------------

const wchar_t* AppUI::PopupTitleW(PopupKind kind) {
    switch (kind) {
        case PopupKind::NoProfiles:   return L"提示";
        case PopupKind::AdminWarning: return L"权限提示";
        case PopupKind::Error:        return L"错误";
        default:                      return L"";
    }
}

void AppUI::ShowPendingPopup() {
    PopupKind kind = PopupKind::None;
    std::string text;
    {
        std::lock_guard<std::mutex> lk(data_mutex_);
        kind = popup_pending_;
        popup_pending_ = PopupKind::None;
        text = popup_text_;
    }
    if (kind == PopupKind::None) return;

    const std::wstring wtext = winutil::Utf8ToWide(text);

    if (kind == PopupKind::AdminWarning) {
        TASKDIALOG_BUTTON buttons[2] = {
            { 1001, L"以管理员身份重启" },
            { IDOK, L"确定" },
        };
        TASKDIALOGCONFIG cfg{};
        cfg.cbSize = sizeof(cfg);
        cfg.hwndParent = hwnd_;
        cfg.hInstance = hinstance_;
        cfg.pszWindowTitle = L"权限提示";
        cfg.pszMainInstruction = L"需要管理员权限";
        cfg.pszContent = wtext.c_str();
        cfg.dwCommonButtons = TDCBF_NO_BUTTON;
        cfg.pButtons = buttons;
        cfg.cButtons = 2;
        cfg.nDefaultButton = IDOK;
        int clicked = IDOK;
        TaskDialogIndirect(&cfg, &clicked, nullptr, nullptr);
        if (clicked == 1001) {
            winutil::RelaunchAsAdmin();
            PostQuitMessage(0);
        }
        return;
    }

    const UINT icon = (kind == PopupKind::Error) ? MB_ICONERROR : MB_ICONINFORMATION;
    MessageBoxW(hwnd_, wtext.c_str(), PopupTitleW(kind), MB_OK | icon);
}

// ---------------------------------------------------------------------------
// Status bar
// ---------------------------------------------------------------------------

void AppUI::SetStatus(const std::wstring& s) {
    SendMessageW(status_, SB_SETTEXTW, 0, reinterpret_cast<LPARAM>(s.c_str()));
}

std::wstring AppUI::ComposeStatus() {
    bool ok = false;
    std::size_t count = 0;
    std::string export_msg;
    const bool scanning = scanning_.load();
    {
        std::lock_guard<std::mutex> lk(data_mutex_);
        ok = last_scan_ok_;
        count = profiles_.size();
        export_msg = export_message_;
    }
    if (scanning) return L"正在扫描 WiFi 配置文件...";
    if (!ok) return L"扫描失败";
    if (!export_msg.empty()) return winutil::Utf8ToWide(export_msg);
    if (count == 0) return L"未找到 WiFi 配置";
    return L"成功加载 " + std::to_wstring(count) + L" 个 WiFi 配置";
}

// ---------------------------------------------------------------------------
// Export (UI-independent, carried over from the previous version)
// ---------------------------------------------------------------------------

void AppUI::ExportProfiles() {
    std::vector<WifiProfile> snapshot;
    {
        std::lock_guard<std::mutex> lock(data_mutex_);
        snapshot = profiles_;
        export_message_.clear();
    }
    if (snapshot.empty()) {
        export_message_ = "没有可导出的数据";
        SetStatus(winutil::Utf8ToWide(export_message_));
        return;
    }

    wchar_t path[MAX_PATH] = L"wifi_scan_result.txt";
    OPENFILENAMEW ofn{};
    ofn.lStructSize = sizeof(ofn);
    ofn.hwndOwner = hwnd_;
    ofn.lpstrFilter = L"文本文件 (*.txt)\0*.txt\0所有文件 (*.*)\0*.*\0";
    ofn.lpstrFile = path;
    ofn.nMaxFile = MAX_PATH;
    ofn.lpstrDefExt = L"txt";
    ofn.Flags = OFN_EXPLORER | OFN_OVERWRITEPROMPT | OFN_PATHMUSTEXIST | OFN_HIDEREADONLY;
    if (!GetSaveFileNameW(&ofn)) return;  // user cancelled

    std::string content;
    content += "共" + std::to_string(snapshot.size()) + " 个 WiFi 配置文件\n";
    for (const WifiProfile& p : snapshot) {
        content += std::to_string(p.index) + "\t" + p.name + "\t" + p.password;
        if (p.is_current) content += "\t当前连接";
        if (p.needs_admin) content += "\t需要管理员权限";
        if (p.is_open) content += "\t开放网络";
        content += "\n";
    }

    std::ofstream out(path, std::ios::binary | std::ios::trunc);
    if (!out) {
        export_message_ = "导出失败";
        SetStatus(winutil::Utf8ToWide(export_message_));
        return;
    }
    // UTF-8 BOM so Windows Notepad / Excel detect the encoding correctly.
    const char bom[3] = {'\xEF', '\xBB', '\xBF'};
    out.write(bom, 3);
    out.write(content.data(), static_cast<std::streamsize>(content.size()));
    out.close();

    export_message_ = "已导出 " + std::to_string(snapshot.size()) + " 个 WiFi 配置";
    SetStatus(winutil::Utf8ToWide(export_message_));
}

// ---------------------------------------------------------------------------
// Screenshot self-check (--screenshot <png>)
// ---------------------------------------------------------------------------

bool AppUI::CaptureClientToPng(const std::wstring& path) {
    RECT rc;
    if (!GetClientRect(hwnd_, &rc)) return false;
    const int w = rc.right - rc.left;
    const int h = rc.bottom - rc.top;
    if (w <= 0 || h <= 0) return false;

    HDC src = GetDC(hwnd_);
    if (!src) return false;
    HDC mem = CreateCompatibleDC(src);
    BITMAPINFO bi{};
    bi.bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
    bi.bmiHeader.biWidth = w;
    bi.bmiHeader.biHeight = -h;   // top-down so the DIB matches screen orientation
    bi.bmiHeader.biPlanes = 1;
    bi.bmiHeader.biBitCount = 32;
    bi.bmiHeader.biCompression = BI_RGB;

    void* bits = nullptr;
    HBITMAP bmp = CreateDIBSection(mem, &bi, DIB_RGB_COLORS, &bits, nullptr, 0);
    if (!bmp) { DeleteDC(mem); ReleaseDC(hwnd_, src); return false; }
    HGDIOBJ old = SelectObject(mem, bmp);

    // PrintWindow captures themed control content reliably; fall back to BitBlt
    // from the client DC if it is unavailable.
    bool ok = PrintWindow(hwnd_, mem, PW_CLIENTONLY | PW_RENDERFULLCONTENT) != 0;
    if (!ok) ok = BitBlt(mem, 0, 0, w, h, src, 0, 0, SRCCOPY) != 0;

    if (ok && bits) {
        ok = SavePngViaWic(path, static_cast<const uint8_t*>(bits),
                           static_cast<UINT>(w), static_cast<UINT>(h),
                           static_cast<UINT>(w * 4));
    } else {
        ok = false;
    }

    SelectObject(mem, old);
    DeleteObject(bmp);
    DeleteDC(mem);
    ReleaseDC(hwnd_, src);
    return ok;
}

void AppUI::OnScreenshotTimer() {
    if (screenshot_timer_) {
        KillTimer(hwnd_, screenshot_timer_);
        screenshot_timer_ = 0;
    }
    CaptureClientToPng(screenshot_path_);
    PostQuitMessage(0);
}

// ---------------------------------------------------------------------------
// Window procedure
// ---------------------------------------------------------------------------

LRESULT CALLBACK AppUI::WndProc(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
    if (msg == WM_NCCREATE) {
        auto* cs = reinterpret_cast<CREATESTRUCTW*>(lp);
        SetWindowLongPtrW(hwnd, GWLP_USERDATA,
                          reinterpret_cast<LONG_PTR>(cs->lpCreateParams));
    }
    AppUI* self = reinterpret_cast<AppUI*>(GetWindowLongPtrW(hwnd, GWLP_USERDATA));

    switch (msg) {
        case WM_COMMAND:
            if (self) {
                switch (LOWORD(wp)) {
                    case IDC_REFRESH: self->StartScan(); break;
                    case IDC_EXPORT:  self->ExportProfiles(); break;
                }
            }
            return 0;

        case WM_NOTIFY: {
            if (self) {
                const NMHDR* nm = reinterpret_cast<const NMHDR*>(lp);
                if (nm->hwndFrom == self->list_ && nm->code == NM_DBLCLK) {
                    self->OnListDoubleClick();
                }
            }
            return 0;
        }

        case WM_CONTEXTMENU:
            // Unified context-menu handling (mouse right-click + keyboard menu key).
            if (self && reinterpret_cast<HWND>(wp) == self->list_) {
                self->OnListContextMenu(GET_X_LPARAM(lp), GET_Y_LPARAM(lp));
            }
            return 0;

        case WM_APP_SCAN_COMPLETE:
            if (self) self->OnScanComplete();
            return 0;

        case WM_TIMER:
            if (self && wp == self->screenshot_timer_) self->OnScreenshotTimer();
            return 0;

        case WM_DPICHANGED:
            if (self) {
                self->HandleDpiChanged(HIWORD(wp),
                                       reinterpret_cast<const RECT*>(lp));
            }
            return 0;

        case WM_ERASEBKGND: {
            // Fill the gaps between child controls with the window color.
            HDC dc = reinterpret_cast<HDC>(wp);
            RECT rc;
            GetClientRect(hwnd, &rc);
            FillRect(dc, &rc, GetSysColorBrush(COLOR_BTNFACE));
            return 1;
        }

        case WM_DESTROY:
            PostQuitMessage(0);
            return 0;
    }
    return DefWindowProcW(hwnd, msg, wp, lp);
}
