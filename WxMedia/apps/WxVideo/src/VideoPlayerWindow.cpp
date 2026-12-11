#include "VideoPlayerWindow.h"

#include <windows.h>
#include <windowsx.h>
#include <commctrl.h>
#include <commdlg.h>
#include <shellapi.h>
#include <shlwapi.h>

#include <algorithm>
#include <cmath>
#include <filesystem>
#include <string>

#include "resource.h"
#include "wxcore/FileAssociation.h"
#include "wxcore/Messages.h"
#include "wxcore/WindowPlacement.h"
#include "wxui/Dpi.h"
#include "wxui/Theme.h"
#include "wxvideo/Messages.h"

namespace {

constexpr wchar_t kWindowClass[] = L"WxVideoMainWindow";
constexpr wchar_t kVideoClass[] = L"WxVideoSurface";
constexpr wchar_t kSettingsKey[] = L"Software\\WxVideo\\Player";
constexpr int kStatusId = 200;
constexpr UINT_PTR kUiTimer = 1;
constexpr UINT_PTR kHideControlsTimer = 2;
constexpr int kControlBarDip = 56;

const wxcore::AssociationFormat kVideoFormats[] = {
    {L".mp4", L"WxVideo.mp4", L"MP4 视频文件", L"video/mp4",        2},
    {L".m4v", L"WxVideo.m4v", L"M4V 视频文件", L"video/x-m4v",      2},
    {L".mov", L"WxVideo.mov", L"MOV 视频文件", L"video/quicktime",  3},
    {L".avi", L"WxVideo.avi", L"AVI 视频文件", L"video/x-msvideo",  4},
    {L".wmv", L"WxVideo.wmv", L"WMV 视频文件", L"video/x-ms-wmv",   5},
    {L".mkv", L"WxVideo.mkv", L"MKV 视频文件", L"video/x-matroska", 6},
};

const wxcore::AssociationApp kVideoApp{
    L"WxVideo",
    L"WxVideo.exe",
    L"WxVideo 视频播放器",
    L"video",
    kVideoFormats,
    _countof(kVideoFormats)};

std::wstring FileName(const std::wstring& path) {
    return std::filesystem::path(path).filename().wstring();
}

} // namespace

VideoPlayerWindow::VideoPlayerWindow(HINSTANCE instance) : instance_(instance) {
}

VideoPlayerWindow::~VideoPlayerWindow() {
    engine_.Shutdown();
    DeleteFonts();
}

const wchar_t* VideoPlayerWindow::ClassName() {
    return kWindowClass;
}

int VideoPlayerWindow::Dpi() const {
    return wxui::GetDpi(window_);
}

int VideoPlayerWindow::Scale(int value) const {
    return wxui::Scale(value, dpi_);
}

bool VideoPlayerWindow::Create() {
    dpi_ = Dpi();
    CreateFonts();
    DetectTheme();

    WNDCLASSEXW wc{};
    wc.cbSize = sizeof(wc);
    wc.style = CS_HREDRAW | CS_VREDRAW | CS_DBLCLKS;
    wc.lpfnWndProc = WndProc;
    wc.hInstance = instance_;
    wc.hCursor = LoadCursorW(nullptr, IDC_ARROW);
    wc.hIcon = LoadIconW(instance_, MAKEINTRESOURCEW(IDI_APP));
    wc.hIconSm = wc.hIcon;
    wc.hbrBackground = nullptr;
    wc.lpszClassName = kWindowClass;
    RegisterClassExW(&wc);

    WNDCLASSEXW videoClass{};
    videoClass.cbSize = sizeof(videoClass);
    videoClass.style = CS_HREDRAW | CS_VREDRAW | CS_DBLCLKS;
    videoClass.lpfnWndProc = VideoProc;
    videoClass.hInstance = instance_;
    videoClass.hCursor = LoadCursorW(nullptr, IDC_ARROW);
    videoClass.hbrBackground = reinterpret_cast<HBRUSH>(GetStockObject(BLACK_BRUSH));
    videoClass.lpszClassName = kVideoClass;
    RegisterClassExW(&videoClass);

    menu_ = BuildMenu();

    int width = Scale(960);
    int height = Scale(640);
    int x = CW_USEDEFAULT;
    int y = CW_USEDEFAULT;
    wxcore::WindowPlacementState placement{};
    if (wxcore::LoadWindowPlacement(kSettingsKey, &placement) && placement.hasWindowRect) {
        x = placement.windowRect.left;
        y = placement.windowRect.top;
        width = placement.windowRect.right - placement.windowRect.left;
        height = placement.windowRect.bottom - placement.windowRect.top;
    }

    window_ = CreateWindowExW(
        0, kWindowClass, L"WxVideo",
        WS_OVERLAPPEDWINDOW,
        x, y, width, height,
        nullptr, menu_, instance_, this);
    if (!window_) {
        return false;
    }

    video_ = CreateWindowExW(
        0, kVideoClass, L"",
        WS_CHILD | WS_VISIBLE | WS_CLIPSIBLINGS,
        0, 0, 1, 1,
        window_, nullptr, instance_, this);
    if (!video_) {
        return false;
    }

    status_ = CreateWindowExW(
        0, STATUSCLASSNAMEW, nullptr,
        WS_CHILD | WS_VISIBLE | SBARS_SIZEGRIP,
        0, 0, 0, 0,
        window_, reinterpret_cast<HMENU>(kStatusId), instance_, nullptr);
    if (status_ && fontUi_) {
        SendMessageW(status_, WM_SETFONT, reinterpret_cast<WPARAM>(fontUi_), TRUE);
    }

    if (!engine_.Initialize(window_, video_)) {
        SetStatus(L"无法初始化 Media Foundation 视频引擎");
        MessageBoxW(window_, L"无法初始化 Media Foundation 视频引擎。", L"WxVideo", MB_OK | MB_ICONERROR);
    } else {
        engine_.SetVolume(volume_);
        engine_.SetMuted(muted_);
    }

    DragAcceptFiles(window_, TRUE);
    Layout();
    SetStatus(L"打开视频或拖入文件");
    UpdateMenuChecks();
    SetTimer(window_, kUiTimer, 200, nullptr);
    return true;
}

void VideoPlayerWindow::Show(int command) {
    if (!window_) {
        return;
    }
    ShowWindow(window_, command);
    UpdateWindow(window_);
    SetFocus(window_);
}

HMENU VideoPlayerWindow::BuildMenu() {
    HMENU fileMenu = CreatePopupMenu();
    AppendMenuW(fileMenu, MF_STRING, IDM_FILE_OPEN, L"打开(&O)...\tCtrl+O");
    AppendMenuW(fileMenu, MF_STRING, IDM_FILE_SET_DEFAULT, L"设为默认视频播放器(&D)...");
    AppendMenuW(fileMenu, MF_SEPARATOR, 0, nullptr);
    AppendMenuW(fileMenu, MF_STRING, IDM_FILE_EXIT, L"退出(&X)\tAlt+F4");

    HMENU playMenu = CreatePopupMenu();
    AppendMenuW(playMenu, MF_STRING, IDM_PLAY_TOGGLE, L"播放/暂停(&P)\tSpace");
    AppendMenuW(playMenu, MF_STRING, IDM_PLAY_STOP, L"停止(&S)");
    AppendMenuW(playMenu, MF_STRING, IDM_PLAY_MUTE, L"静音(&M)\tM");

    HMENU viewMenu = CreatePopupMenu();
    AppendMenuW(viewMenu, MF_STRING, IDM_VIEW_FULLSCREEN, L"全屏(&F)\tF11");

    HMENU helpMenu = CreatePopupMenu();
    AppendMenuW(helpMenu, MF_STRING, IDM_HELP_ABOUT, L"关于(&A)...");

    HMENU menu = CreateMenu();
    AppendMenuW(menu, MF_POPUP, reinterpret_cast<UINT_PTR>(fileMenu), L"文件(&F)");
    AppendMenuW(menu, MF_POPUP, reinterpret_cast<UINT_PTR>(playMenu), L"播放(&P)");
    AppendMenuW(menu, MF_POPUP, reinterpret_cast<UINT_PTR>(viewMenu), L"视图(&V)");
    AppendMenuW(menu, MF_POPUP, reinterpret_cast<UINT_PTR>(helpMenu), L"帮助(&H)");
    return menu;
}

void VideoPlayerWindow::CreateFonts() {
    DeleteFonts();
    fontUi_ = CreateFontW(
        -MulDiv(9, dpi_, 72), 0, 0, 0, FW_NORMAL, FALSE, FALSE, FALSE,
        DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS,
        CLEARTYPE_QUALITY, DEFAULT_PITCH, L"Segoe UI");
}

void VideoPlayerWindow::DeleteFonts() {
    if (fontUi_) {
        DeleteObject(fontUi_);
        fontUi_ = nullptr;
    }
}

void VideoPlayerWindow::DetectTheme() {
    theme_ = wxui::DetectTheme();
}

RECT VideoPlayerWindow::ContentRect() const {
    RECT client{};
    GetClientRect(window_, &client);
    if (status_ && IsWindowVisible(status_) && !fullscreen_) {
        RECT status{};
        GetWindowRect(status_, &status);
        POINT points[2] = {{status.left, status.top}, {status.right, status.bottom}};
        MapWindowPoints(HWND_DESKTOP, window_, points, 2);
        client.bottom = std::max<LONG>(0, points[0].y);
    }
    return client;
}

RECT VideoPlayerWindow::ControlBarRect() const {
    RECT content = ContentRect();
    if (fullscreen_ && !controlsVisible_) {
        content.top = content.bottom;
        return content;
    }
    const int bar = Scale(kControlBarDip);
    content.top = std::max<LONG>(0, content.bottom - bar);
    return content;
}

RECT VideoPlayerWindow::ProgressTrackRect() const {
    RECT bar = ControlBarRect();
    const int pad = Scale(12);
    bar.left += pad;
    bar.right -= pad;
    bar.top += Scale(10);
    bar.bottom = bar.top + Scale(6);
    return bar;
}

RECT VideoPlayerWindow::LetterboxVideoRect(const RECT& area) const {
    DWORD nativeW = 0;
    DWORD nativeH = 0;
    engine_.GetNativeSize(&nativeW, &nativeH);
    if (nativeW == 0 || nativeH == 0) {
        return area;
    }
    const double areaW = static_cast<double>(area.right - area.left);
    const double areaH = static_cast<double>(area.bottom - area.top);
    if (areaW <= 1.0 || areaH <= 1.0) {
        return area;
    }
    const double scale = std::min(areaW / nativeW, areaH / nativeH);
    const int drawW = static_cast<int>(nativeW * scale);
    const int drawH = static_cast<int>(nativeH * scale);
    const int left = area.left + static_cast<int>((areaW - drawW) / 2.0);
    const int top = area.top + static_cast<int>((areaH - drawH) / 2.0);
    return RECT{left, top, left + drawW, top + drawH};
}

void VideoPlayerWindow::Layout() {
    if (!window_) {
        return;
    }
    if (status_) {
        ShowWindow(status_, fullscreen_ ? SW_HIDE : SW_SHOW);
        SendMessageW(status_, WM_SIZE, 0, 0);
    }
    SyncVideoSurface();
    InvalidateRect(window_, nullptr, FALSE);
}

void VideoPlayerWindow::SyncVideoSurface() {
    if (!video_) {
        return;
    }
    RECT content = ContentRect();
    if (!fullscreen_ || controlsVisible_) {
        content.bottom = std::max<LONG>(content.top, ControlBarRect().top);
    }
    const RECT videoRect = LetterboxVideoRect(content);
    MoveWindow(
        video_,
        videoRect.left, videoRect.top,
        videoRect.right - videoRect.left,
        videoRect.bottom - videoRect.top,
        TRUE);

    RECT local{0, 0, videoRect.right - videoRect.left, videoRect.bottom - videoRect.top};
    engine_.UpdateVideoRect(local);
}

void VideoPlayerWindow::SetStatus(const std::wstring& text) {
    if (status_) {
        SendMessageW(status_, SB_SETTEXTW, 0, reinterpret_cast<LPARAM>(text.c_str()));
    }
}

void VideoPlayerWindow::UpdateTitle() {
    if (!window_) {
        return;
    }
    if (path_.empty()) {
        SetWindowTextW(window_, L"WxVideo");
    } else {
        SetWindowTextW(window_, (FileName(path_) + L" - WxVideo").c_str());
    }
}

void VideoPlayerWindow::UpdateMenuChecks() {
    if (!menu_) {
        return;
    }
    CheckMenuItem(menu_, IDM_VIEW_FULLSCREEN, MF_BYCOMMAND | (fullscreen_ ? MF_CHECKED : MF_UNCHECKED));
    CheckMenuItem(menu_, IDM_PLAY_MUTE, MF_BYCOMMAND | (muted_ ? MF_CHECKED : MF_UNCHECKED));
}

std::wstring VideoPlayerWindow::FormatTime(long long ms) const {
    if (ms < 0) {
        ms = 0;
    }
    const long long total = ms / 1000;
    const long long hours = total / 3600;
    const long long minutes = (total % 3600) / 60;
    const long long seconds = total % 60;
    wchar_t buffer[32] = {};
    if (hours > 0) {
        swprintf(buffer, 32, L"%lld:%02lld:%02lld", hours, minutes, seconds);
    } else {
        swprintf(buffer, 32, L"%02lld:%02lld", minutes, seconds);
    }
    return buffer;
}

void VideoPlayerWindow::PaintControls(HDC dc, const RECT& client) {
    HBRUSH background = CreateSolidBrush(theme_.background);
    FillRect(dc, &client, background);
    DeleteObject(background);

    if (fullscreen_ && !controlsVisible_) {
        return;
    }

    const RECT bar = ControlBarRect();
    if (bar.top >= bar.bottom) {
        return;
    }
    HBRUSH barBrush = CreateSolidBrush(theme_.coverBackground);
    FillRect(dc, &bar, barBrush);
    DeleteObject(barBrush);

    const RECT track = ProgressTrackRect();
    HBRUSH trackBrush = CreateSolidBrush(theme_.separator);
    FillRect(dc, &track, trackBrush);
    DeleteObject(trackBrush);

    const long long pos = draggingProgress_ ? dragPositionMs_ : positionMs_;
    if (durationMs_ > 0) {
        const int width = track.right - track.left;
        const int filled = static_cast<int>(width * (static_cast<double>(pos) / durationMs_));
        RECT fill = track;
        fill.right = fill.left + std::clamp(filled, 0, width);
        HBRUSH fillBrush = CreateSolidBrush(theme_.accent);
        FillRect(dc, &fill, fillBrush);
        DeleteObject(fillBrush);
    }

    SetBkMode(dc, TRANSPARENT);
    SetTextColor(dc, theme_.text);
    HGDIOBJ oldFont = fontUi_ ? SelectObject(dc, fontUi_) : nullptr;
    const std::wstring timeText = FormatTime(pos) + L" / " + FormatTime(durationMs_);
    RECT timeRect = bar;
    timeRect.left += Scale(12);
    timeRect.top = track.bottom + Scale(6);
    DrawTextW(dc, timeText.c_str(), -1, &timeRect, DT_LEFT | DT_SINGLELINE | DT_NOPREFIX);

    const std::wstring hint = playing_ ? L"Space 暂停" : L"Space 播放";
    RECT hintRect = bar;
    hintRect.right -= Scale(12);
    hintRect.top = track.bottom + Scale(6);
    DrawTextW(dc, hint.c_str(), -1, &hintRect, DT_RIGHT | DT_SINGLELINE | DT_NOPREFIX);
    if (oldFont) {
        SelectObject(dc, oldFont);
    }
}

void VideoPlayerWindow::OpenFileDialog() {
    wchar_t file[MAX_PATH] = {};
    OPENFILENAMEW ofn{};
    ofn.lStructSize = sizeof(ofn);
    ofn.hwndOwner = window_;
    ofn.lpstrFile = file;
    ofn.nMaxFile = MAX_PATH;
    ofn.lpstrFilter =
        L"视频文件\0*.mp4;*.m4v;*.mov;*.avi;*.wmv;*.mkv;*.webm\0"
        L"所有文件\0*.*\0";
    ofn.nFilterIndex = 1;
    ofn.Flags = OFN_FILEMUSTEXIST | OFN_PATHMUSTEXIST | OFN_EXPLORER;
    if (GetOpenFileNameW(&ofn)) {
        OpenPath(file);
    }
}

void VideoPlayerWindow::OpenPath(const std::wstring& path) {
    if (path.empty()) {
        return;
    }
    if (GetFileAttributesW(path.c_str()) == INVALID_FILE_ATTRIBUTES) {
        SetStatus(L"文件不存在：" + FileName(path));
        MessageBoxW(window_, (L"找不到文件：\n" + path).c_str(), L"WxVideo", MB_OK | MB_ICONWARNING);
        return;
    }

    path_ = path;
    durationMs_ = 0;
    positionMs_ = 0;
    playing_ = false;
    UpdateTitle();
    SetStatus(L"正在打开：" + FileName(path));
    if (!engine_.Open(path, true)) {
        SetStatus(L"无法打开：" + FileName(path));
    }
    SyncVideoSurface();
}

void VideoPlayerWindow::TogglePlayPause() {
    if (path_.empty()) {
        OpenFileDialog();
        return;
    }
    engine_.TogglePlayPause();
}

void VideoPlayerWindow::SeekBy(long long deltaMs) {
    if (durationMs_ <= 0) {
        return;
    }
    const long long next = std::clamp(positionMs_ + deltaMs, 0LL, durationMs_);
    engine_.SetPositionMs(next);
    positionMs_ = next;
    InvalidateRect(window_, nullptr, FALSE);
}

void VideoPlayerWindow::AdjustVolume(int delta) {
    volume_ = std::clamp(volume_ + delta, 0, 100);
    if (muted_ && delta > 0) {
        muted_ = false;
        engine_.SetMuted(false);
    }
    engine_.SetVolume(volume_);
    SetStatus(L"音量 " + std::to_wstring(volume_) + L"%");
    UpdateMenuChecks();
}

void VideoPlayerWindow::ToggleMute() {
    muted_ = !muted_;
    engine_.SetMuted(muted_);
    SetStatus(muted_ ? L"已静音" : L"已取消静音");
    UpdateMenuChecks();
}

void VideoPlayerWindow::ToggleFullscreen() {
    if (!window_) {
        return;
    }
    if (!fullscreen_) {
        savedPlacement_.length = sizeof(savedPlacement_);
        GetWindowPlacement(window_, &savedPlacement_);
        savedStyle_ = static_cast<DWORD>(GetWindowLongPtrW(window_, GWL_STYLE));
        savedExStyle_ = static_cast<DWORD>(GetWindowLongPtrW(window_, GWL_EXSTYLE));
        SetMenu(window_, nullptr);
        SetWindowLongPtrW(window_, GWL_STYLE, WS_POPUP | WS_VISIBLE);
        SetWindowLongPtrW(window_, GWL_EXSTYLE, WS_EX_TOPMOST);
        HMONITOR monitor = MonitorFromWindow(window_, MONITOR_DEFAULTTONEAREST);
        MONITORINFO info{};
        info.cbSize = sizeof(info);
        GetMonitorInfoW(monitor, &info);
        SetWindowPos(
            window_, HWND_TOPMOST,
            info.rcMonitor.left, info.rcMonitor.top,
            info.rcMonitor.right - info.rcMonitor.left,
            info.rcMonitor.bottom - info.rcMonitor.top,
            SWP_FRAMECHANGED | SWP_SHOWWINDOW);
        fullscreen_ = true;
        controlsVisible_ = true;
        SetTimer(window_, kHideControlsTimer, 2000, nullptr);
    } else {
        SetWindowLongPtrW(window_, GWL_STYLE, savedStyle_);
        SetWindowLongPtrW(window_, GWL_EXSTYLE, savedExStyle_);
        SetMenu(window_, menu_);
        SetWindowPlacement(window_, &savedPlacement_);
        SetWindowPos(window_, HWND_NOTOPMOST, 0, 0, 0, 0,
                     SWP_NOMOVE | SWP_NOSIZE | SWP_FRAMECHANGED | SWP_SHOWWINDOW);
        fullscreen_ = false;
        controlsVisible_ = true;
        KillTimer(window_, kHideControlsTimer);
    }
    Layout();
    UpdateMenuChecks();
}

void VideoPlayerWindow::SaveSettings() {
    if (window_ && !fullscreen_) {
        wxcore::SaveWindowPlacement(kSettingsKey, window_);
    }
}

void VideoPlayerWindow::SetDefaultPlayer() {
    if (!wxcore::FileAssociation::RegisterAll(kVideoApp)) {
        MessageBoxW(window_, L"注册视频文件关联失败。", L"WxVideo", MB_OK | MB_ICONERROR);
        return;
    }
    wxcore::FileAssociation::SetDefaultWhereUnset(kVideoApp);
    MessageBoxW(
        window_,
        L"已注册 MP4 / M4V / MOV / AVI / WMV / MKV 文件关联。\n"
        L"尚未设置过默认程序的格式已尝试设为 WxVideo。\n\n"
        L"Windows 10/11 不允许程序静默覆盖用户已有的默认应用。\n"
        L"接下来将打开系统设置，请在“默认应用”中为剩余格式选择 WxVideo。",
        L"WxVideo",
        MB_OK | MB_ICONINFORMATION);
    wxcore::FileAssociation::OpenDefaultAppsSettings();
}

void VideoPlayerWindow::ShowAbout() {
    MessageBoxW(
        window_,
        L"WxVideo\n基于 Media Foundation Media Engine 的轻量视频播放器。\n"
        L"快捷键：Space 播放/暂停，左右箭头 seek，上下箭头音量，F11 全屏。",
        L"关于 WxVideo",
        MB_OK | MB_ICONINFORMATION);
}

std::wstring VideoPlayerWindow::ErrorText(LPARAM code) const {
    switch (static_cast<USHORT>(code)) {
    case MF_MEDIA_ENGINE_ERR_ABORTED:
        return L"播放已中止";
    case MF_MEDIA_ENGINE_ERR_NETWORK:
        return L"网络错误";
    case MF_MEDIA_ENGINE_ERR_DECODE:
        return L"解码失败（可能缺少编解码器）";
    case MF_MEDIA_ENGINE_ERR_SRC_NOT_SUPPORTED:
        return L"格式不受支持或文件无法访问";
    default:
        return L"播放出错（代码 " + std::to_wstring(static_cast<unsigned long>(code)) + L"）";
    }
}

void VideoPlayerWindow::OnVideoEvent(WPARAM type, LPARAM data) {
    switch (static_cast<wxvideo::VideoEventType>(type)) {
    case wxvideo::VideoEventType::LoadedMetadata:
    case wxvideo::VideoEventType::CanPlay:
    case wxvideo::VideoEventType::DurationChanged:
        durationMs_ = data > 0 ? static_cast<long long>(data) : engine_.GetDurationMs();
        SyncVideoSurface();
        SetStatus(L"就绪：" + FileName(path_));
        InvalidateRect(window_, nullptr, FALSE);
        break;
    case wxvideo::VideoEventType::Playing:
        playing_ = true;
        SetStatus(L"播放中");
        InvalidateRect(window_, nullptr, FALSE);
        break;
    case wxvideo::VideoEventType::Paused:
        playing_ = false;
        SetStatus(L"已暂停");
        InvalidateRect(window_, nullptr, FALSE);
        break;
    case wxvideo::VideoEventType::Ended:
        playing_ = false;
        positionMs_ = durationMs_;
        SetStatus(L"播放结束");
        InvalidateRect(window_, nullptr, FALSE);
        break;
    case wxvideo::VideoEventType::Error: {
        playing_ = false;
        const std::wstring text = ErrorText(data);
        SetStatus(text);
        MessageBoxW(window_, text.c_str(), L"WxVideo", MB_OK | MB_ICONWARNING);
        break;
    }
    }
}

void VideoPlayerWindow::OnTimer() {
    if (!draggingProgress_) {
        positionMs_ = engine_.GetPositionMs();
    }
    if (!fullscreen_) {
        RECT bar = ControlBarRect();
        InvalidateRect(window_, &bar, FALSE);
    }
}

void VideoPlayerWindow::OnDropFiles(HDROP drop) {
    const UINT count = DragQueryFileW(drop, 0xFFFFFFFF, nullptr, 0);
    if (count > 0) {
        wchar_t path[MAX_PATH] = {};
        if (DragQueryFileW(drop, 0, path, MAX_PATH) > 0) {
            OpenPath(path);
        }
    }
    DragFinish(drop);
}

void VideoPlayerWindow::HandleCopyData(const std::wstring& path) {
    if (!path.empty()) {
        OpenPath(path);
    }
}

void VideoPlayerWindow::OnCopyData(const COPYDATASTRUCT* data) {
    if (!data || data->dwData != kCopyDataMagic || !data->lpData || data->cbData < sizeof(wchar_t)) {
        return;
    }
    const wchar_t* text = static_cast<const wchar_t*>(data->lpData);
    const size_t maxChars = data->cbData / sizeof(wchar_t);
    const size_t length = wcsnlen(text, maxChars);
    if (length > 0) {
        HandleCopyData(std::wstring(text, length));
    }
}

void VideoPlayerWindow::OpenFromCommandLine(const std::wstring& commandLine) {
    if (commandLine.empty()) {
        return;
    }
    int argc = 0;
    LPWSTR* argv = CommandLineToArgvW(commandLine.c_str(), &argc);
    if (!argv) {
        return;
    }
    if (argc > 1 && argv[1] && argv[1][0] != L'-') {
        OpenPath(argv[1]);
    }
    LocalFree(argv);
}

LRESULT CALLBACK VideoPlayerWindow::VideoProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam) {
    VideoPlayerWindow* self = reinterpret_cast<VideoPlayerWindow*>(GetWindowLongPtrW(window, GWLP_USERDATA));
    if (message == WM_NCCREATE) {
        auto* create = reinterpret_cast<CREATESTRUCTW*>(lParam);
        self = static_cast<VideoPlayerWindow*>(create->lpCreateParams);
        SetWindowLongPtrW(window, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(self));
    }
    if (!self) {
        return DefWindowProcW(window, message, wParam, lParam);
    }
    switch (message) {
    case WM_LBUTTONDBLCLK:
        self->ToggleFullscreen();
        return 0;
    case WM_LBUTTONDOWN:
        SetFocus(self->window_);
        self->TogglePlayPause();
        return 0;
    default:
        break;
    }
    return DefWindowProcW(window, message, wParam, lParam);
}

LRESULT CALLBACK VideoPlayerWindow::WndProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam) {
    VideoPlayerWindow* self = reinterpret_cast<VideoPlayerWindow*>(GetWindowLongPtrW(window, GWLP_USERDATA));
    if (message == WM_NCCREATE) {
        auto* create = reinterpret_cast<CREATESTRUCTW*>(lParam);
        self = static_cast<VideoPlayerWindow*>(create->lpCreateParams);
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

LRESULT VideoPlayerWindow::HandleMessage(UINT message, WPARAM wParam, LPARAM lParam) {
    switch (message) {
    case WM_SIZE:
        Layout();
        return 0;

    case WM_PAINT: {
        PAINTSTRUCT paint{};
        HDC dc = BeginPaint(window_, &paint);
        RECT client{};
        GetClientRect(window_, &client);
        HDC memory = CreateCompatibleDC(dc);
        HBITMAP bitmap = CreateCompatibleBitmap(dc, client.right, client.bottom);
        HGDIOBJ oldBitmap = SelectObject(memory, bitmap);
        PaintControls(memory, client);
        BitBlt(dc, 0, 0, client.right, client.bottom, memory, 0, 0, SRCCOPY);
        SelectObject(memory, oldBitmap);
        DeleteObject(bitmap);
        DeleteDC(memory);
        EndPaint(window_, &paint);
        return 0;
    }

    case WM_ERASEBKGND:
        return 1;

    case WM_COMMAND:
        switch (LOWORD(wParam)) {
        case IDM_FILE_OPEN:
            OpenFileDialog();
            return 0;
        case IDM_FILE_SET_DEFAULT:
            SetDefaultPlayer();
            return 0;
        case IDM_FILE_EXIT:
            SendMessageW(window_, WM_CLOSE, 0, 0);
            return 0;
        case IDM_PLAY_TOGGLE:
            TogglePlayPause();
            return 0;
        case IDM_PLAY_STOP:
            engine_.Stop();
            playing_ = false;
            positionMs_ = 0;
            SetStatus(L"已停止");
            InvalidateRect(window_, nullptr, FALSE);
            return 0;
        case IDM_PLAY_MUTE:
            ToggleMute();
            return 0;
        case IDM_VIEW_FULLSCREEN:
            ToggleFullscreen();
            return 0;
        case IDM_HELP_ABOUT:
            ShowAbout();
            return 0;
        default:
            break;
        }
        break;

    case wxvideo::WM_APP_VIDEO_EVENT:
        OnVideoEvent(wParam, lParam);
        return 0;

    case WM_TIMER:
        if (wParam == kUiTimer) {
            OnTimer();
        } else if (wParam == kHideControlsTimer) {
            KillTimer(window_, kHideControlsTimer);
            if (fullscreen_ && controlsVisible_ && !draggingProgress_) {
                controlsVisible_ = false;
                Layout();
            }
        }
        return 0;

    case WM_COPYDATA:
        OnCopyData(reinterpret_cast<const COPYDATASTRUCT*>(lParam));
        return TRUE;

    case WM_DROPFILES:
        OnDropFiles(reinterpret_cast<HDROP>(wParam));
        return 0;

    case WM_LBUTTONDOWN: {
        const POINT point{GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam)};
        const RECT track = ProgressTrackRect();
        if (!fullscreen_ && PtInRect(&track, point) && durationMs_ > 0) {
            draggingProgress_ = true;
            SetCapture(window_);
            const int width = track.right - track.left;
            const int x = std::clamp<int>(point.x - track.left, 0, width);
            dragPositionMs_ = width > 0 ? durationMs_ * x / width : 0;
            InvalidateRect(window_, nullptr, FALSE);
            return 0;
        }
        break;
    }

    case WM_MOUSEMOVE: {
        if (fullscreen_) {
            if (!controlsVisible_) {
                controlsVisible_ = true;
                Layout();
            }
            SetTimer(window_, kHideControlsTimer, 2000, nullptr);
        }
        if (draggingProgress_ && durationMs_ > 0) {
            const POINT point{GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam)};
            const RECT track = ProgressTrackRect();
            const int width = track.right - track.left;
            const int x = std::clamp<int>(point.x - track.left, 0, width);
            dragPositionMs_ = width > 0 ? durationMs_ * x / width : 0;
            InvalidateRect(window_, nullptr, FALSE);
            return 0;
        }
        break;
    }

    case WM_LBUTTONUP:
        if (draggingProgress_) {
            draggingProgress_ = false;
            ReleaseCapture();
            engine_.SetPositionMs(dragPositionMs_);
            positionMs_ = dragPositionMs_;
            return 0;
        }
        break;

    case WM_LBUTTONDBLCLK:
        ToggleFullscreen();
        return 0;

    case WM_MOUSEWHEEL: {
        const int delta = GET_WHEEL_DELTA_WPARAM(wParam) > 0 ? 5 : -5;
        AdjustVolume(delta);
        return 0;
    }

    case WM_KEYDOWN:
        switch (wParam) {
        case VK_SPACE:
            TogglePlayPause();
            return 0;
        case VK_LEFT:
            SeekBy(-5000);
            return 0;
        case VK_RIGHT:
            SeekBy(5000);
            return 0;
        case VK_UP:
            AdjustVolume(5);
            return 0;
        case VK_DOWN:
            AdjustVolume(-5);
            return 0;
        case 'M':
            ToggleMute();
            return 0;
        case VK_F11:
            ToggleFullscreen();
            return 0;
        case VK_ESCAPE:
            if (fullscreen_) {
                ToggleFullscreen();
            }
            return 0;
        case 'O':
            if (GetKeyState(VK_CONTROL) < 0) {
                OpenFileDialog();
            }
            return 0;
        default:
            break;
        }
        break;

    case WM_GETMINMAXINFO: {
        auto* info = reinterpret_cast<MINMAXINFO*>(lParam);
        info->ptMinTrackSize.x = Scale(480);
        info->ptMinTrackSize.y = Scale(320);
        return 0;
    }

    case WM_DPICHANGED: {
        dpi_ = static_cast<int>(HIWORD(wParam));
        CreateFonts();
        if (status_ && fontUi_) {
            SendMessageW(status_, WM_SETFONT, reinterpret_cast<WPARAM>(fontUi_), TRUE);
        }
        const RECT* suggested = reinterpret_cast<const RECT*>(lParam);
        if (suggested) {
            SetWindowPos(
                window_, nullptr,
                suggested->left, suggested->top,
                suggested->right - suggested->left,
                suggested->bottom - suggested->top,
                SWP_NOZORDER | SWP_NOACTIVATE);
        }
        Layout();
        return 0;
    }

    case WM_SETTINGCHANGE:
        DetectTheme();
        InvalidateRect(window_, nullptr, TRUE);
        return 0;

    case WM_CLOSE:
        KillTimer(window_, kUiTimer);
        SaveSettings();
        engine_.Shutdown();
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
