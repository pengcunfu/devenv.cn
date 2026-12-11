#include "MainWindow.h"

#include <windows.h>
#include <windowsx.h>
#include <commctrl.h>
#include <dwmapi.h>
#include <mfmediaengine.h>
#include <shellapi.h>
#include <shobjidl.h>
#include <shlwapi.h>

#include <algorithm>
#include <cstdio>
#include <filesystem>
#include <string>
#include <thread>
#include <vector>

#include "wxcore/Messages.h"
#include "wxaudio/Messages.h"
#include "wxcore/CoverLoader.h"
#include "wxcore/FileAssociation.h"
#include "wxaudio/LyricsFile.h"
#include "wxaudio/PlaylistStore.h"
#include "wxaudio/ShellMetadata.h"
#include "resource.h"
#include "DesktopLyricsWindow.h"
#include "PlaylistWindow.h"
#include "wxcore/ComPtr.h"
#include "wxcore/Log.h"

namespace {

#ifndef DWMWA_USE_IMMERSIVE_DARK_MODE
#define DWMWA_USE_IMMERSIVE_DARK_MODE 20
#endif

constexpr wchar_t kWindowClass[] = L"WxMusicMainWindow";
constexpr int kStatusId = 100;
constexpr UINT_PTR kProgressTimer = 1;

const wxcore::AssociationFormat kMusicFormats[] = {
    {L".mp3",  L"WxMusic.mp3",  L"MP3 音频文件",  L"audio/mpeg",     2},
    {L".wav",  L"WxMusic.wav",  L"WAV 音频文件",  L"audio/wav",      3},
    {L".flac", L"WxMusic.flac", L"FLAC 音频文件", L"audio/flac",     4},
    {L".m4a",  L"WxMusic.m4a",  L"M4A 音频文件",  L"audio/mp4",      5},
    {L".aac",  L"WxMusic.aac",  L"AAC 音频文件",  L"audio/aac",      6},
    {L".wma",  L"WxMusic.wma",  L"WMA 音频文件",  L"audio/x-ms-wma", 7},
    {L".ogg",  L"WxMusic.ogg",  L"OGG 音频文件",  L"audio/ogg",      8},
};

const wxcore::AssociationApp kMusicApp{
    L"WxMusic",
    L"WxMusic.exe",
    L"WxMusic 本地音乐播放器",
    L"audio",
    kMusicFormats,
    _countof(kMusicFormats)};

std::wstring FormatTime(long long ms) {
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

} // namespace

MainWindow::MainWindow(HINSTANCE instance) : instance_(instance) {
}

MainWindow::~MainWindow() {
    if (playlistWindow_) {
        playlistWindow_->Destroy();
    }
    if (lyricsWindow_) {
        lyricsWindow_->Destroy();
    }
    if (coverBitmap_) {
        DeleteObject(coverBitmap_);
        coverBitmap_ = nullptr;
    }
    StopTimer();
    engine_.Shutdown();
    DeleteFonts();
}

const wchar_t* MainWindow::ClassName() {
    return kWindowClass;
}

int MainWindow::Dpi() const {
    return wxui::GetDpi(window_);
}

int MainWindow::Scale(int value) const {
    return wxui::Scale(value, dpi_);
}

RECT MainWindow::ContentRect() const {
    RECT client{};
    GetClientRect(window_, &client);
    if (status_) {
        RECT status{};
        if (GetWindowRect(status_, &status)) {
            POINT points[2] = {{status.left, status.top}, {status.right, status.bottom}};
            MapWindowPoints(HWND_DESKTOP, window_, points, 2);
            client.bottom = std::max<LONG>(0, points[0].y);
        }
    }
    return client;
}

void MainWindow::CreateFonts() {
    DeleteFonts();
    const int uiHeight = -MulDiv(9, dpi_, 72);
    const int titleHeight = -MulDiv(15, dpi_, 72);
    const int iconHeight = -MulDiv(30, dpi_, 72);
    fontUi_ = CreateFontW(uiHeight, 0, 0, 0, FW_NORMAL, FALSE, FALSE, FALSE,
                          DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS,
                          CLEARTYPE_QUALITY, DEFAULT_PITCH, L"Segoe UI");
    fontTitle_ = CreateFontW(titleHeight, 0, 0, 0, FW_SEMIBOLD, FALSE, FALSE, FALSE,
                             DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS,
                             CLEARTYPE_QUALITY, DEFAULT_PITCH, L"Segoe UI");
    fontSmall_ = CreateFontW(uiHeight, 0, 0, 0, FW_NORMAL, FALSE, FALSE, FALSE,
                             DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS,
                             CLEARTYPE_QUALITY, DEFAULT_PITCH, L"Segoe UI");
    fontIcon_ = CreateFontW(iconHeight, 0, 0, 0, FW_NORMAL, FALSE, FALSE, FALSE,
                            DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS,
                            CLEARTYPE_QUALITY, DEFAULT_PITCH, L"Segoe UI Symbol");
}

void MainWindow::DeleteFonts() {
    if (fontUi_) {
        DeleteObject(fontUi_);
        fontUi_ = nullptr;
    }
    if (fontTitle_) {
        DeleteObject(fontTitle_);
        fontTitle_ = nullptr;
    }
    if (fontSmall_) {
        DeleteObject(fontSmall_);
        fontSmall_ = nullptr;
    }
    if (fontIcon_) {
        DeleteObject(fontIcon_);
        fontIcon_ = nullptr;
    }
}

void MainWindow::DetectTheme() {
    theme_ = wxui::DetectTheme();
    dark_ = theme_.dark;
}

void MainWindow::ApplyTheme() {
    if (!window_) {
        return;
    }
    const BOOL dark = dark_ ? TRUE : FALSE;
    DwmSetWindowAttribute(window_, DWMWA_USE_IMMERSIVE_DARK_MODE, &dark, sizeof(dark));
    SetWindowPos(window_, nullptr, 0, 0, 0, 0,
                 SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
    if (status_ && fontSmall_) {
        SendMessageW(status_, WM_SETFONT, reinterpret_cast<WPARAM>(fontSmall_), TRUE);
    }
    InvalidateRect(window_, nullptr, TRUE);
}

void MainWindow::CenterWindow() {
    if (!window_) {
        return;
    }
    RECT rect{};
    GetWindowRect(window_, &rect);
    const int width = rect.right - rect.left;
    const int height = rect.bottom - rect.top;
    HMONITOR monitor = MonitorFromWindow(window_, MONITOR_DEFAULTTONEAREST);
    MONITORINFO info{};
    info.cbSize = sizeof(info);
    if (!GetMonitorInfoW(monitor, &info)) {
        return;
    }
    const int x = info.rcWork.left + (info.rcWork.right - info.rcWork.left - width) / 2;
    const int y = info.rcWork.top + (info.rcWork.bottom - info.rcWork.top - height) / 2;
    SetWindowPos(window_, nullptr, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
}

HMENU MainWindow::BuildMenu() {
    HMENU fileMenu = CreatePopupMenu();
    AppendMenuW(fileMenu, MF_STRING, IDM_FILE_OPEN, L"打开文件(&O)...\tCtrl+O");
    AppendMenuW(fileMenu, MF_STRING, IDM_FILE_SET_DEFAULT, L"设为默认播放器(&D)...");
    AppendMenuW(fileMenu, MF_SEPARATOR, 0, nullptr);
    AppendMenuW(fileMenu, MF_STRING, IDM_FILE_EXIT, L"退出(&X)\tAlt+F4");

    playMenu_ = CreatePopupMenu();
    AppendMenuW(playMenu_, MF_STRING, IDM_PLAY_PLAYPAUSE, L"播放 / 暂停(&P)\tSpace");
    AppendMenuW(playMenu_, MF_STRING, IDM_PLAY_STOP, L"停止(&S)\tCtrl+.");
    AppendMenuW(playMenu_, MF_SEPARATOR, 0, nullptr);
    AppendMenuW(playMenu_, MF_STRING, IDM_PLAY_PREV, L"上一首(&B)\tCtrl+Left");
    AppendMenuW(playMenu_, MF_STRING, IDM_PLAY_NEXT, L"下一首(&N)\tCtrl+Right");
    AppendMenuW(playMenu_, MF_SEPARATOR, 0, nullptr);
    AppendMenuW(playMenu_, MF_STRING, IDM_MODE_ORDER, L"顺序播放");
    AppendMenuW(playMenu_, MF_STRING, IDM_MODE_LOOP, L"列表循环");
    AppendMenuW(playMenu_, MF_STRING, IDM_MODE_RANDOM, L"随机播放");
    AppendMenuW(playMenu_, MF_STRING, IDM_MODE_SINGLE, L"单曲循环");

    viewMenu_ = CreatePopupMenu();
    AppendMenuW(viewMenu_, MF_STRING, IDM_VIEW_PLAYLIST, L"播放列表(&L)\tCtrl+L");
    AppendMenuW(viewMenu_, MF_STRING, IDM_VIEW_LYRICS, L"桌面歌词(&D)\tCtrl+D");
    AppendMenuW(viewMenu_, MF_SEPARATOR, 0, nullptr);
    AppendMenuW(viewMenu_, MF_STRING, IDM_VIEW_TOPMOST, L"始终置顶(&T)");

    HMENU helpMenu = CreatePopupMenu();
    AppendMenuW(helpMenu, MF_STRING, IDM_HELP_ABOUT, L"关于(&A)...");

    HMENU menu = CreateMenu();
    AppendMenuW(menu, MF_POPUP, reinterpret_cast<UINT_PTR>(fileMenu), L"文件(&F)");
    AppendMenuW(menu, MF_POPUP, reinterpret_cast<UINT_PTR>(playMenu_), L"播放(&P)");
    AppendMenuW(menu, MF_POPUP, reinterpret_cast<UINT_PTR>(viewMenu_), L"视图(&V)");
    AppendMenuW(menu, MF_POPUP, reinterpret_cast<UINT_PTR>(helpMenu), L"帮助(&H)");
    return menu;
}

bool MainWindow::Create() {
    LogLine(L"MainWindow::Create begin");
    settings_.Load();
    LogLine(L"settings loaded");
    dpi_ = Dpi();
    CreateFonts();
    LogLine(L"fonts created");

    WNDCLASSEXW wc{};
    wc.cbSize = sizeof(wc);
    wc.style = CS_HREDRAW | CS_VREDRAW;
    wc.lpfnWndProc = WndProc;
    wc.hInstance = instance_;
    wc.hCursor = LoadCursorW(nullptr, IDC_ARROW);
    wc.hIcon = LoadIconW(instance_, MAKEINTRESOURCEW(IDI_APP));
    wc.hIconSm = wc.hIcon;
    wc.hbrBackground = nullptr;
    wc.lpszClassName = kWindowClass;
    RegisterClassExW(&wc);

    menu_ = BuildMenu();

    int width = Scale(520);
    int height = Scale(280);
    int x = CW_USEDEFAULT;
    int y = CW_USEDEFAULT;
    if (settings_.hasWindowRect) {
        x = settings_.windowRect.left;
        y = settings_.windowRect.top;
        width = settings_.windowRect.right - settings_.windowRect.left;
        height = settings_.windowRect.bottom - settings_.windowRect.top;
    }

    window_ = CreateWindowExW(
        0, kWindowClass, L"WxMusic", WS_OVERLAPPEDWINDOW,
        x, y, width, height,
        nullptr, menu_, instance_, this);
    if (!window_) {
        LogLine(L"CreateWindowExW failed");
        return false;
    }
    LogLine(L"window created hwnd=" + std::to_wstring(reinterpret_cast<ULONG_PTR>(window_)));

    status_ = CreateWindowExW(
        0, STATUSCLASSNAMEW, nullptr,
        WS_CHILD | WS_VISIBLE | SBARS_SIZEGRIP,
        0, 0, 0, 0,
        window_, reinterpret_cast<HMENU>(kStatusId), instance_, nullptr);
    if (status_ && fontSmall_) {
        SendMessageW(status_, WM_SETFONT, reinterpret_cast<WPARAM>(fontSmall_), TRUE);
    }
    SendMessageW(status_, WM_SIZE, 0, 0);

    DetectTheme();
    ApplyTheme();
    Layout();

    LogLine(L"initializing player engine");
    if (!engine_.Initialize(window_)) {
        LogLine(L"player engine init failed");
        SetStatus(L"音频引擎初始化失败");
        MessageBoxW(window_, L"无法初始化 Media Foundation 音频引擎。", L"WxMusic", MB_OK | MB_ICONERROR);
    } else {
        LogLine(L"player engine initialized");
        engine_.SetVolume(settings_.volume);
        engine_.SetMuted(settings_.muted);
    }

    playlist_.SetMode(settings_.mode);
    PlaylistStore::Load(playlist_);
    LogLine(L"playlist loaded size=" + std::to_wstring(playlist_.Size())
            + L" current=" + std::to_wstring(playlist_.CurrentIndex()));
    if (playlist_.Size() > 0) {
        playlist_.SetCurrent(0);
        if (const Track* track = playlist_.CurrentTrack()) {
            durationMs_ = track->durationMs;
        }
        RequestCover();
        LoadLyricsForCurrent();
    }

    DragAcceptFiles(window_, TRUE);
    UpdateMenuChecks();
    if (!settings_.hasWindowRect) {
        CenterWindow();
    }

    if (playlist_.Size() > 0) {
        SetStatus(L"就绪：" + std::to_wstring(playlist_.Size()) + L" 首");
    } else {
        SetStatus(L"就绪");
    }
    InvalidateRect(window_, nullptr, TRUE);
    LogLine(L"MainWindow::Create done");
    return true;
}

void MainWindow::Show(int cmdShow) {
    if (!window_) {
        return;
    }
    ShowWindow(window_, cmdShow);
    UpdateWindow(window_);
    SetFocus(window_);
}

void MainWindow::Layout() {
    if (!window_) {
        return;
    }
    SendMessageW(status_, WM_SIZE, 0, 0);

    const RECT client = ContentRect();
    const int width = client.right;
    const int bottom = client.bottom;
    const int margin = Scale(16);
    const int gap = Scale(12);

    int coverSize = Scale(128);
    if (width < Scale(520)) {
        coverSize = Scale(112);
    }
    if (width < Scale(460)) {
        coverSize = Scale(96);
    }

    const int coverTop = std::max(margin, (bottom - coverSize) / 2);
    coverRect_ = {margin, coverTop, margin + coverSize, coverTop + coverSize};

    const int rightX = coverRect_.right + gap;
    const int rightWidth = std::max(0, width - rightX - margin);
    const int titleHeight = Scale(22);
    const int subtitleHeight = Scale(17);
    const int smallGap = Scale(6);
    const int progressHeight = Scale(18);
    const int controlHeight = Scale(30);
    const int middleGap = Scale(8);
    const int blockHeight = titleHeight + subtitleHeight + smallGap + progressHeight + middleGap + controlHeight;
    int blockTop = coverTop + (coverSize - blockHeight) / 2;
    if (blockTop < margin) {
        blockTop = margin;
    }

    titleRect_ = {rightX, blockTop, rightX + rightWidth, blockTop + titleHeight};
    subtitleRect_ = {rightX, titleRect_.bottom, rightX + rightWidth, titleRect_.bottom + subtitleHeight};

    const int progressTop = subtitleRect_.bottom + smallGap;
    progressRowRect_ = {rightX, progressTop, rightX + rightWidth, progressTop + progressHeight};
    const int timeWidth = Scale(40);
    const int trackHeight = Scale(4);
    const int trackTop = progressRowRect_.top + (progressHeight - trackHeight) / 2;
    progressTrackRect_ = {
        progressRowRect_.left + timeWidth + Scale(4),
        trackTop,
        progressRowRect_.right - timeWidth - Scale(4),
        trackTop + trackHeight};
    timeLeftRect_ = {progressRowRect_.left, progressRowRect_.top, progressRowRect_.left + timeWidth, progressRowRect_.bottom};
    timeRightRect_ = {progressRowRect_.right - timeWidth, progressRowRect_.top, progressRowRect_.right, progressRowRect_.bottom};

    const int controlTop = progressRowRect_.bottom + middleGap;
    const int button = Scale(28);
    const int playButton = Scale(32);
    const int buttonGap = Scale(6);
    const int smallTop = controlTop + (playButton - button) / 2;
    prevRect_ = {rightX, smallTop, rightX + button, smallTop + button};
    playRect_ = {prevRect_.right + buttonGap, controlTop, prevRect_.right + buttonGap + playButton, controlTop + playButton};
    nextRect_ = {playRect_.right + buttonGap, smallTop, playRect_.right + buttonGap + button, smallTop + button};

    int cursor = progressRowRect_.right;
    const int utilitySize = Scale(28);
    const int utilityTop = controlTop + (playButton - utilitySize) / 2;
    lyricsRect_ = {cursor - utilitySize, utilityTop, cursor, utilityTop + utilitySize};
    cursor = lyricsRect_.left - buttonGap;
    listRect_ = {cursor - utilitySize, utilityTop, cursor, utilityTop + utilitySize};
    cursor = listRect_.left - buttonGap;
    const int modeWidth = Scale(40);
    modeRect_ = {cursor - modeWidth, utilityTop, cursor, utilityTop + utilitySize};
    cursor = modeRect_.left - buttonGap;

    showVolumeSlider_ = rightWidth >= Scale(300);
    if (showVolumeSlider_) {
        const int sliderWidth = Scale(64);
        const int sliderTop = controlTop + (playButton - Scale(4)) / 2;
        volumeSliderRect_ = {cursor - sliderWidth, sliderTop, cursor, sliderTop + Scale(4)};
        cursor = volumeSliderRect_.left - buttonGap;
    } else {
        volumeSliderRect_ = {};
    }
    const int volumeButton = Scale(24);
    volumeButtonRect_ = {
        cursor - volumeButton,
        utilityTop + (utilitySize - volumeButton) / 2,
        cursor,
        utilityTop + (utilitySize - volumeButton) / 2 + volumeButton};

    InvalidateRect(window_, nullptr, FALSE);
}

int MainWindow::HitTest(POINT point) const {
    if (showVolumeSlider_ && PtInRect(&volumeSliderRect_, point)) {
        return ControlVolumeSlider;
    }
    if (PtInRect(&progressRowRect_, point) && point.x >= progressTrackRect_.left && point.x <= progressTrackRect_.right) {
        return ControlProgress;
    }
    if (PtInRect(&prevRect_, point)) return ControlPrev;
    if (PtInRect(&playRect_, point)) return ControlPlayPause;
    if (PtInRect(&nextRect_, point)) return ControlNext;
    if (PtInRect(&volumeButtonRect_, point)) return ControlVolumeButton;
    if (PtInRect(&modeRect_, point)) return ControlMode;
    if (PtInRect(&listRect_, point)) return ControlList;
    if (PtInRect(&lyricsRect_, point)) return ControlLyrics;
    return ControlNone;
}

void MainWindow::SetStatus(const std::wstring& text) {
    if (status_) {
        SendMessageW(status_, SB_SETTEXTW, 0, reinterpret_cast<LPARAM>(text.c_str()));
    }
}

void MainWindow::UpdateMenuChecks() {
    if (!playMenu_ || !viewMenu_) {
        return;
    }
    CheckMenuRadioItem(
        playMenu_, IDM_MODE_ORDER, IDM_MODE_SINGLE,
        IDM_MODE_ORDER + static_cast<int>(playlist_.Mode()), MF_BYCOMMAND);
    CheckMenuItem(viewMenu_, IDM_VIEW_TOPMOST, MF_BYCOMMAND | (alwaysOnTop_ ? MF_CHECKED : MF_UNCHECKED));
    const bool lyricsVisible = lyricsWindow_ && lyricsWindow_->IsVisible();
    CheckMenuItem(viewMenu_, IDM_VIEW_LYRICS, MF_BYCOMMAND | (lyricsVisible ? MF_CHECKED : MF_UNCHECKED));
    const bool hasTracks = playlist_.Size() > 0;
    EnableMenuItem(playMenu_, IDM_PLAY_PREV, MF_BYCOMMAND | (hasTracks ? MF_ENABLED : MF_GRAYED));
    EnableMenuItem(playMenu_, IDM_PLAY_NEXT, MF_BYCOMMAND | (hasTracks ? MF_ENABLED : MF_GRAYED));
}

void MainWindow::FillRoundRect(HDC dc, const RECT& rect, COLORREF color, int radius) const {
    HBRUSH brush = CreateSolidBrush(color);
    HPEN pen = CreatePen(PS_SOLID, 1, color);
    HGDIOBJ oldBrush = SelectObject(dc, brush);
    HGDIOBJ oldPen = SelectObject(dc, pen);
    RoundRect(dc, rect.left, rect.top, rect.right, rect.bottom, radius, radius);
    SelectObject(dc, oldBrush);
    SelectObject(dc, oldPen);
    DeleteObject(brush);
    DeleteObject(pen);
}

void MainWindow::DrawCenteredText(HDC dc, const RECT& rect, const std::wstring& text, HFONT font, COLORREF color, UINT flags) const {
    SetBkMode(dc, TRANSPARENT);
    SetTextColor(dc, color);
    HGDIOBJ oldFont = font ? SelectObject(dc, font) : nullptr;
    RECT copy = rect;
    DrawTextW(dc, text.c_str(), static_cast<int>(text.size()),
              &copy, DT_CENTER | DT_VCENTER | DT_SINGLELINE | DT_NOPREFIX | flags);
    if (oldFont) {
        SelectObject(dc, oldFont);
    }
}

void MainWindow::DrawCover(HDC dc) {
    FillRoundRect(dc, coverRect_, theme_.coverBackground, Scale(12));
    if (!coverBitmap_) {
        DrawCenteredText(dc, coverRect_, L"♪", fontIcon_, theme_.coverForeground);
        return;
    }

    HRGN region = CreateRoundRectRgn(
        coverRect_.left, coverRect_.top, coverRect_.right + 1, coverRect_.bottom + 1,
        Scale(12), Scale(12));
    const int saved = SaveDC(dc);
    SelectClipRgn(dc, region);
    SetStretchBltMode(dc, HALFTONE);
    SetBrushOrgEx(dc, coverRect_.left, coverRect_.top, nullptr);
    BITMAP bitmap{};
    if (GetObjectW(coverBitmap_, sizeof(bitmap), &bitmap) == 0 ||
        bitmap.bmWidth <= 0 || bitmap.bmHeight <= 0) {
        RestoreDC(dc, saved);
        DeleteObject(region);
        return;
    }
    HDC memory = CreateCompatibleDC(dc);
    HGDIOBJ oldBitmap = SelectObject(memory, coverBitmap_);
    StretchBlt(
        dc, coverRect_.left, coverRect_.top,
        coverRect_.right - coverRect_.left,
        coverRect_.bottom - coverRect_.top,
        memory, 0, 0, bitmap.bmWidth, bitmap.bmHeight, SRCCOPY);
    SelectObject(memory, oldBitmap);
    DeleteDC(memory);
    RestoreDC(dc, saved);
    DeleteObject(region);
}

void MainWindow::DrawInfo(HDC dc) {
    const Track* track = playlist_.CurrentTrack();
    const std::wstring title = track ? TrackDisplayTitle(*track) : L"未在播放";
    std::wstring subtitle;
    if (track) {
        subtitle = TrackArtistLine(*track);
    } else {
        subtitle = L"打开音频文件开始播放";
    }

    SetBkMode(dc, TRANSPARENT);
    SetTextColor(dc, theme_.text);
    HGDIOBJ oldFont = fontTitle_ ? SelectObject(dc, fontTitle_) : nullptr;
    RECT titleBox = titleRect_;
    DrawTextW(dc, title.c_str(), static_cast<int>(title.size()),
              &titleBox, DT_LEFT | DT_VCENTER | DT_SINGLELINE | DT_END_ELLIPSIS | DT_NOPREFIX);
    if (oldFont) {
        SelectObject(dc, oldFont);
    }

    SetTextColor(dc, theme_.secondary);
    oldFont = fontSmall_ ? SelectObject(dc, fontSmall_) : nullptr;
    RECT subtitleRect = subtitleRect_;
    DrawTextW(dc, subtitle.c_str(), static_cast<int>(subtitle.size()),
              &subtitleRect, DT_LEFT | DT_VCENTER | DT_SINGLELINE | DT_END_ELLIPSIS | DT_NOPREFIX);
    if (oldFont) {
        SelectObject(dc, oldFont);
    }
}

void MainWindow::DrawProgress(HDC dc) {
    const long long shown = draggingProgress_ ? dragPositionMs_ : positionMs_;
    const int trackWidth = progressTrackRect_.right - progressTrackRect_.left;
    const int trackHeight = progressTrackRect_.bottom - progressTrackRect_.top;

    FillRoundRect(dc, progressTrackRect_, theme_.separator, trackHeight);

    int filled = 0;
    if (durationMs_ > 0 && trackWidth > 0) {
        filled = static_cast<int>((shown * trackWidth) / durationMs_);
        filled = std::clamp(filled, 0, trackWidth);
    }
    if (filled > 0) {
        RECT fillRect = progressTrackRect_;
        fillRect.right = fillRect.left + filled;
        FillRoundRect(dc, fillRect, theme_.accent, trackHeight);
    }

    if (durationMs_ > 0 && (hover_ == ControlProgress || draggingProgress_)) {
        const int x = progressTrackRect_.left + filled;
        const int y = progressTrackRect_.top + trackHeight / 2;
        const int radius = Scale(5);
        HBRUSH brush = CreateSolidBrush(theme_.accent);
        HPEN pen = CreatePen(PS_SOLID, 1, theme_.accent);
        HGDIOBJ oldBrush = SelectObject(dc, brush);
        HGDIOBJ oldPen = SelectObject(dc, pen);
        Ellipse(dc, x - radius, y - radius, x + radius, y + radius);
        SelectObject(dc, oldBrush);
        SelectObject(dc, oldPen);
        DeleteObject(brush);
        DeleteObject(pen);
    }

    DrawCenteredText(dc, timeLeftRect_, FormatTime(shown), fontSmall_, theme_.secondary);
    DrawCenteredText(dc, timeRightRect_, FormatTime(durationMs_), fontSmall_, theme_.secondary);
}

void MainWindow::DrawIconBackground(HDC dc, const RECT& rect, Control control) const {
    const bool hover = hover_ == control;
    const bool pressed = pressed_ == control;
    if (hover || pressed) {
        FillRoundRect(dc, rect, pressed ? theme_.pressed : theme_.hover, Scale(4));
    }
}

void MainWindow::DrawTransport(HDC dc, const RECT& rect, Control control, bool hovered, bool pressed) {
    if (hovered || pressed) {
        FillRoundRect(dc, rect, pressed ? theme_.pressed : theme_.hover, Scale(4));
    }

    const bool enabled = playlist_.Size() > 0;
    COLORREF color = enabled ? theme_.text : theme_.disabled;
    HBRUSH brush = CreateSolidBrush(color);
    HPEN pen = CreatePen(PS_SOLID, 1, color);
    HGDIOBJ oldBrush = SelectObject(dc, brush);
    HGDIOBJ oldPen = SelectObject(dc, pen);

    const int w = rect.right - rect.left;
    const int h = rect.bottom - rect.top;
    const int cx = rect.left + w / 2;
    const int cy = rect.top + h / 2;

    if (control == ControlPrev) {
        const int barW = std::max(2, w / 10);
        const int triH = h / 2;
        const int triW = w / 4;
        RECT bar{rect.left + w / 4, cy - triH / 2, rect.left + w / 4 + barW, cy + triH / 2};
        FillRect(dc, &bar, brush);
        POINT points[3] = {
            {rect.left + w / 4 + barW + triW, cy - triH / 2},
            {rect.left + w / 4 + barW + triW, cy + triH / 2},
            {rect.left + w / 4 + barW, cy}};
        Polygon(dc, points, 3);
    } else if (control == ControlNext) {
        const int barW = std::max(2, w / 10);
        const int triH = h / 2;
        const int triW = w / 4;
        RECT bar{rect.right - w / 4 - barW, cy - triH / 2, rect.right - w / 4, cy + triH / 2};
        FillRect(dc, &bar, brush);
        POINT points[3] = {
            {rect.right - w / 4 - barW - triW, cy - triH / 2},
            {rect.right - w / 4 - barW - triW, cy + triH / 2},
            {rect.right - w / 4 - barW, cy}};
        Polygon(dc, points, 3);
    } else if (control == ControlPlayPause) {
        if (playing_) {
            const int barW = std::max(3, w / 9);
            const int barH = h / 2;
            RECT left{cx - barW - 2, cy - barH / 2, cx - 2, cy + barH / 2};
            RECT right{cx + 2, cy - barH / 2, cx + barW + 2, cy + barH / 2};
            FillRect(dc, &left, brush);
            FillRect(dc, &right, brush);
        } else {
            const int triW = w / 4;
            const int triH = h / 2;
            POINT points[3] = {
                {cx - triW / 2, cy - triH / 2},
                {cx - triW / 2, cy + triH / 2},
                {cx + triW / 2, cy}};
            Polygon(dc, points, 3);
        }
    }

    SelectObject(dc, oldBrush);
    SelectObject(dc, oldPen);
    DeleteObject(brush);
    DeleteObject(pen);
}

void MainWindow::DrawSpeaker(HDC dc, const RECT& rect, bool hovered, bool pressed) {
    if (hovered || pressed) {
        FillRoundRect(dc, rect, pressed ? theme_.pressed : theme_.hover, Scale(4));
    }

    const int w = rect.right - rect.left;
    const int h = rect.bottom - rect.top;
    const int cx = rect.left + w / 2;
    const int cy = rect.top + h / 2;
    const int bodyW = std::max(2, w / 7);
    const int bodyH = std::max(3, h / 3);
    const int coneW = std::max(3, w / 5);
    const int coneH = std::max(4, h / 2);
    const int bodyX = cx - (bodyW + coneW) / 2;

    RECT body{bodyX, cy - bodyH / 2, bodyX + bodyW, cy + bodyH / 2};
    POINT cone[4] = {
        {bodyX + bodyW, cy - bodyH / 2},
        {bodyX + bodyW + coneW, cy - coneH / 2},
        {bodyX + bodyW + coneW, cy + coneH / 2},
        {bodyX + bodyW, cy + bodyH / 2}};

    HBRUSH brush = CreateSolidBrush(theme_.text);
    HPEN pen = CreatePen(PS_SOLID, 1, theme_.text);
    HGDIOBJ oldBrush = SelectObject(dc, brush);
    HGDIOBJ oldPen = SelectObject(dc, pen);
    FillRect(dc, &body, brush);
    Polygon(dc, cone, 4);
    SelectObject(dc, oldBrush);
    SelectObject(dc, oldPen);
    DeleteObject(brush);
    DeleteObject(pen);

    if (settings_.muted) {
        HPEN xPen = CreatePen(PS_SOLID, std::max(1, Scale(1)), theme_.text);
        HGDIOBJ old = SelectObject(dc, xPen);
        MoveToEx(dc, rect.left + (rect.right - rect.left) * 2 / 3, rect.top + (rect.bottom - rect.top) / 3, nullptr);
        LineTo(dc, rect.right - (rect.right - rect.left) / 4, rect.bottom - (rect.bottom - rect.top) / 3);
        MoveToEx(dc, rect.right - (rect.right - rect.left) / 4, rect.top + (rect.bottom - rect.top) / 3, nullptr);
        LineTo(dc, rect.left + (rect.right - rect.left) * 2 / 3, rect.bottom - (rect.bottom - rect.top) / 3);
        SelectObject(dc, old);
        DeleteObject(xPen);
    }
}

void MainWindow::DrawVolumeSlider(HDC dc) {
    if (!showVolumeSlider_) {
        return;
    }
    const int height = progressTrackRect_.bottom - progressTrackRect_.top;
    FillRoundRect(dc, volumeSliderRect_, theme_.separator, height);

    const int width = volumeSliderRect_.right - volumeSliderRect_.left;
    int filled = MulDiv(width, settings_.volume, 100);
    filled = std::clamp(filled, 0, width);
    if (filled > 0) {
        RECT fillRect = volumeSliderRect_;
        fillRect.right = fillRect.left + filled;
        FillRoundRect(dc, fillRect, settings_.muted ? theme_.disabled : theme_.accent, height);
    }
}

void MainWindow::DrawTextButton(HDC dc, const RECT& rect, const wchar_t* text, Control control) {
    DrawIconBackground(dc, rect, control);
    DrawCenteredText(dc, rect, text, fontSmall_, theme_.text);
}

void MainWindow::DrawListIcon(HDC dc, const RECT& rect, Control control) {
    DrawIconBackground(dc, rect, control);
    DrawCenteredText(dc, rect, L"列表", fontSmall_, theme_.text);
}

void MainWindow::DrawLyricsIcon(HDC dc, const RECT& rect, Control control) {
    DrawIconBackground(dc, rect, control);
    DrawCenteredText(dc, rect, L"歌词", fontSmall_, theme_.text);
}

void MainWindow::DrawControls(HDC dc) {
    DrawTransport(dc, prevRect_, ControlPrev, hover_ == ControlPrev, pressed_ == ControlPrev);
    DrawTransport(dc, playRect_, ControlPlayPause, hover_ == ControlPlayPause, pressed_ == ControlPlayPause);
    DrawTransport(dc, nextRect_, ControlNext, hover_ == ControlNext, pressed_ == ControlNext);
    DrawSpeaker(dc, volumeButtonRect_, hover_ == ControlVolumeButton, pressed_ == ControlVolumeButton);
    DrawVolumeSlider(dc);
    DrawTextButton(dc, modeRect_, PlayModeName(playlist_.Mode()), ControlMode);
    DrawListIcon(dc, listRect_, ControlList);
    DrawLyricsIcon(dc, lyricsRect_, ControlLyrics);
}

void MainWindow::Paint(HDC dc, const RECT& client) {
    HBRUSH background = CreateSolidBrush(theme_.background);
    FillRect(dc, &client, background);
    DeleteObject(background);

    SetBkMode(dc, TRANSPARENT);
    DrawCover(dc);
    DrawInfo(dc);
    DrawProgress(dc);
    DrawControls(dc);
}

void MainWindow::OpenFileDialog(bool append) {
    ComPtr<IFileOpenDialog> dialog;
    const HRESULT hr = CoCreateInstance(
        CLSID_FileOpenDialog, nullptr, CLSCTX_INPROC_SERVER,
        IID_PPV_ARGS(dialog.GetAddressOf()));
    if (FAILED(hr) || !dialog) {
        return;
    }

    DWORD options = 0;
    dialog->GetOptions(&options);
    dialog->SetOptions(options | FOS_ALLOWMULTISELECT | FOS_FILEMUSTEXIST | FOS_FORCEFILESYSTEM);
    dialog->SetTitle(L"打开音频文件");

    COMDLG_FILTERSPEC filters[] = {
        {L"音频文件", L"*.mp3;*.wav;*.flac;*.m4a;*.aac;*.wma;*.ogg"},
        {L"所有文件", L"*.*"}};
    dialog->SetFileTypes(static_cast<UINT>(_countof(filters)), filters);

    if (FAILED(dialog->Show(window_))) {
        return;
    }

    ComPtr<IShellItemArray> results;
    if (FAILED(dialog->GetResults(results.GetAddressOf())) || !results) {
        return;
    }

    DWORD count = 0;
    results->GetCount(&count);
    std::vector<std::wstring> paths;
    for (DWORD i = 0; i < count; ++i) {
        ComPtr<IShellItem> item;
        if (FAILED(results->GetItemAt(i, item.GetAddressOf())) || !item) {
            continue;
        }
        PWSTR path = nullptr;
        if (SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH, &path)) && path) {
            paths.emplace_back(path);
            CoTaskMemFree(path);
        }
    }
    OpenPaths(paths, !append);
}

void MainWindow::OpenPaths(const std::vector<std::wstring>& paths, bool replace) {
    if (replace) {
        playlist_.Clear();
        engine_.Stop();
        StopTimer();
        playing_ = false;
        loading_ = false;
        positionMs_ = 0;
        durationMs_ = 0;
        loadedSource_.clear();
        ClearCover();
        currentLyrics_ = Lyrics{};
        if (lyricsWindow_) {
            lyricsWindow_->SetLyrics(currentLyrics_);
        }
    }

    int added = 0;
    for (const std::wstring& path : paths) {
        std::error_code ec;
        if (path.empty() || !std::filesystem::exists(path, ec)) {
            continue;
        }
        Track track;
        track.source = path;
        ShellMetadata::Read(path, track);
        if (track.title.empty()) {
            track.title = TrackDisplayTitle(track);
        }
        playlist_.Append(std::move(track));
        ++added;
    }

    if (added == 0) {
        SetStatus(L"没有可播放的音频文件");
        if (replace) {
            InvalidateRect(window_, nullptr, TRUE);
        }
        return;
    }

    if (replace || playlist_.CurrentIndex() < 0) {
        playlist_.SetCurrent(0);
        PlayCurrent();
    } else {
        SetStatus(L"已添加 " + std::to_wstring(added) + L" 首");
    }

    PlaylistStore::Save(playlist_);
    if (playlistWindow_) {
        playlistWindow_->Refresh();
    }
}

void MainWindow::PlayCurrent() {
    const Track* track = playlist_.CurrentTrack();
    if (!track) {
        return;
    }
    positionMs_ = 0;
    durationMs_ = track->durationMs;
    loading_ = true;
    playing_ = false;
    RequestCover();
    LoadLyricsForCurrent();
    SetStatus(L"正在加载：" + TrackDisplayTitle(*track));
    InvalidateRect(window_, nullptr, TRUE);
    if (playlistWindow_) {
        playlistWindow_->Refresh();
    }
    if (engine_.Open(track->source, true)) {
        loadedSource_ = track->source;
    } else {
        loadedSource_.clear();
        loading_ = false;
        SetStatus(L"无法打开文件");
    }
}

void MainWindow::PlayIndex(int index) {
    if (index < 0 || index >= static_cast<int>(playlist_.Size())) {
        return;
    }
    playlist_.SetCurrent(index);
    PlayCurrent();
}

void MainWindow::TogglePlay() {
    if (playlist_.Empty()) {
        OpenFileDialog(false);
        return;
    }
    const Track* track = playlist_.CurrentTrack();
    if (!track) {
        playlist_.SetCurrent(0);
        PlayCurrent();
        return;
    }
    if (loadedSource_ != track->source) {
        PlayCurrent();
        return;
    }
    if (playing_) {
        engine_.Pause();
    } else {
        if (!loading_ && positionMs_ >= durationMs_ && durationMs_ > 0) {
            engine_.SetPositionMs(0);
            positionMs_ = 0;
        }
        engine_.Play();
    }
}

void MainWindow::StopPlayback() {
    engine_.Stop();
    playing_ = false;
    loading_ = false;
    StopTimer();
    positionMs_ = 0;
    SetStatus(L"已停止");
    InvalidateRect(window_, nullptr, TRUE);
}

void MainWindow::NextTrack() {
    const int next = playlist_.NextIndex(true);
    if (next >= 0) {
        PlayIndex(next);
    } else {
        engine_.Stop();
        playing_ = false;
        loading_ = false;
        StopTimer();
        positionMs_ = durationMs_;
        SetStatus(L"播放结束");
        InvalidateRect(window_, nullptr, TRUE);
    }
}

void MainWindow::PrevTrack() {
    const int previous = playlist_.PrevIndex();
    if (previous >= 0) {
        PlayIndex(previous);
    }
}

void MainWindow::SeekTo(long long position) {
    if (durationMs_ > 0) {
        position = std::clamp<long long>(position, 0, durationMs_);
    } else if (position < 0) {
        position = 0;
    }
    positionMs_ = position;
    engine_.SetPositionMs(position);
    UpdateLyricsPosition();
    InvalidateRect(window_, nullptr, FALSE);
}

void MainWindow::AdjustVolume(int delta) {
    settings_.volume = std::clamp(settings_.volume + delta, 0, 100);
    if (settings_.muted) {
        settings_.muted = false;
        engine_.SetMuted(false);
    }
    engine_.SetVolume(settings_.volume);
    SetStatus(L"音量 " + std::to_wstring(settings_.volume) + L"%");
    InvalidateRect(window_, nullptr, FALSE);
}

void MainWindow::ToggleMute() {
    settings_.muted = !settings_.muted;
    engine_.SetMuted(settings_.muted);
    SetStatus(settings_.muted ? L"已静音" : L"已取消静音");
    InvalidateRect(window_, nullptr, FALSE);
}

void MainWindow::CycleMode() {
    SetMode(static_cast<int>(NextPlayMode(playlist_.Mode())));
}

void MainWindow::SetMode(int mode) {
    if (mode < 0 || mode > 3) {
        return;
    }
    playlist_.SetMode(static_cast<PlayMode>(mode));
    settings_.mode = static_cast<PlayMode>(mode);
    UpdateMenuChecks();
    SetStatus(std::wstring(L"播放模式：") + PlayModeName(playlist_.Mode()));
}

void MainWindow::EnsurePlaylistWindow() {
    if (playlistWindow_) {
        return;
    }
    playlistWindow_ = std::make_unique<PlaylistWindow>(playlist_);
    playlistWindow_->SetCallbacks(
        [this](int index) { PlayIndex(index); },
        [this](int index) {
            const bool wasCurrent = playlist_.CurrentIndex() == index;
            playlist_.Remove(static_cast<size_t>(index));
            if (wasCurrent) {
                engine_.Stop();
                playing_ = false;
                loading_ = false;
                StopTimer();
                positionMs_ = 0;
                loadedSource_.clear();
                if (!playlist_.Empty()) {
                    const int next = std::min<int>(index, static_cast<int>(playlist_.Size()) - 1);
                    playlist_.SetCurrent(next);
                    PlayCurrent();
                } else {
                    durationMs_ = 0;
                    ClearCover();
                    currentLyrics_ = Lyrics{};
                    if (lyricsWindow_) {
                        lyricsWindow_->SetLyrics(currentLyrics_);
                    }
                    SetStatus(L"播放列表为空");
                    InvalidateRect(window_, nullptr, TRUE);
                }
            }
            PlaylistStore::Save(playlist_);
            if (playlistWindow_) {
                playlistWindow_->Refresh();
            }
        },
        [this]() { OpenFileDialog(true); },
        [this]() {
            playlist_.Clear();
            engine_.Stop();
            playing_ = false;
            loading_ = false;
            StopTimer();
            positionMs_ = 0;
            durationMs_ = 0;
            loadedSource_.clear();
            ClearCover();
            currentLyrics_ = Lyrics{};
            if (lyricsWindow_) {
                lyricsWindow_->SetLyrics(currentLyrics_);
            }
            PlaylistStore::Save(playlist_);
            if (playlistWindow_) {
                playlistWindow_->Refresh();
            }
            SetStatus(L"播放列表已清空");
            InvalidateRect(window_, nullptr, TRUE);
        });
    playlistWindow_->Create(instance_, window_);
}

void MainWindow::TogglePlaylistWindow() {
    EnsurePlaylistWindow();
    if (playlistWindow_) {
        playlistWindow_->Show();
    }
}

void MainWindow::ClearCover() {
    ++coverGeneration_;
    if (coverBitmap_) {
        DeleteObject(coverBitmap_);
        coverBitmap_ = nullptr;
    }
    InvalidateRect(window_, &coverRect_, FALSE);
}

void MainWindow::RequestCover() {
    ClearCover();
    const Track* track = playlist_.CurrentTrack();
    if (!track || track->isUrl || track->source.empty() || !window_) {
        return;
    }

    const int generation = coverGeneration_;
    const int size = Scale(256);
    const std::wstring path = track->source;
    HWND window = window_;
    std::thread([window, path, size, generation]() {
        const HRESULT com = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
        HBITMAP bitmap = CoverLoader::Load(path, size);
        if (SUCCEEDED(com)) {
            CoUninitialize();
        }
        if (bitmap) {
            PostMessageW(window, WM_APP_COVER_READY, static_cast<WPARAM>(generation), reinterpret_cast<LPARAM>(bitmap));
        }
    }).detach();
}

void MainWindow::LoadLyricsForCurrent() {
    currentLyrics_ = Lyrics{};
    const Track* track = playlist_.CurrentTrack();
    if (track && !track->isUrl && !track->source.empty()) {
        LyricsFile::LoadForAudio(track->source, currentLyrics_);
    }
    LogLine(L"lyrics lines=" + std::to_wstring(currentLyrics_.lines.size()));
    if (lyricsWindow_) {
        lyricsWindow_->SetLyrics(currentLyrics_);
        lyricsWindow_->SetPositionMs(positionMs_);
    }
}

void MainWindow::UpdateLyricsPosition() {
    if (lyricsWindow_) {
        lyricsWindow_->SetPositionMs(positionMs_);
    }
}

void MainWindow::ToggleLyrics() {
    if (!lyricsWindow_) {
        lyricsWindow_ = std::make_unique<DesktopLyricsWindow>();
        if (!lyricsWindow_->Create(instance_)) {
            lyricsWindow_.reset();
            MessageBoxW(window_, L"无法创建桌面歌词窗口。", L"WxMusic", MB_OK | MB_ICONERROR);
            return;
        }
        if (settings_.hasLyricsPosition) {
            lyricsWindow_->MoveTo(settings_.lyricsX, settings_.lyricsY);
        }
        lyricsWindow_->SetLocked(settings_.lyricsLocked);
        lyricsWindow_->SetLyrics(currentLyrics_);
        lyricsWindow_->SetPositionMs(positionMs_);
    }

    if (lyricsWindow_->IsVisible()) {
        lyricsWindow_->Hide();
    } else {
        lyricsWindow_->Show();
        lyricsWindow_->SetLyrics(currentLyrics_);
        lyricsWindow_->SetPositionMs(positionMs_);
    }
    UpdateMenuChecks();
}

void MainWindow::SetDefaultPlayer() {
    if (!wxcore::FileAssociation::RegisterAll(kMusicApp)) {
        MessageBoxW(window_, L"注册文件关联失败。", L"WxMusic", MB_OK | MB_ICONERROR);
        return;
    }
    wxcore::FileAssociation::SetDefaultWhereUnset(kMusicApp);
    MessageBoxW(
        window_,
        L"已注册 MP3 / WAV / FLAC / M4A / AAC / WMA / OGG 文件关联。\n"
        L"尚未设置过默认程序的格式已尝试设为 WxMusic。\n\n"
        L"Windows 10/11 不允许程序静默覆盖用户已有的默认应用。\n"
        L"接下来将打开系统设置，请在“默认应用”中为剩余格式选择 WxMusic。",
        L"WxMusic",
        MB_OK | MB_ICONINFORMATION);
    wxcore::FileAssociation::OpenDefaultAppsSettings();
}

void MainWindow::ShowAbout() {
    MessageBoxW(
        window_,
        L"WxMusic 0.1\n\nC++ / Win32 / Media Foundation\n本地音乐播放器",
        L"关于 WxMusic",
        MB_OK | MB_ICONINFORMATION);
}

void MainWindow::ToggleTopMost() {
    alwaysOnTop_ = !alwaysOnTop_;
    SetWindowPos(
        window_,
        alwaysOnTop_ ? HWND_TOPMOST : HWND_NOTOPMOST,
        0, 0, 0, 0,
        SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    UpdateMenuChecks();
}

void MainWindow::StartTimer() {
    if (!timer_) {
        timer_ = SetTimer(window_, kProgressTimer, 200, nullptr);
    }
}

void MainWindow::StopTimer() {
    if (timer_) {
        KillTimer(window_, kProgressTimer);
        timer_ = 0;
    }
}

void MainWindow::UpdatePlaybackStatus() {
    const Track* track = playlist_.CurrentTrack();
    if (!track) {
        SetStatus(L"就绪");
        return;
    }
    std::wstring title = TrackDisplayTitle(*track);
    if (playing_) {
        SetStatus(L"正在播放：" + title);
    } else {
        SetStatus(L"已暂停：" + title);
    }
}

void MainWindow::SaveState() {
    settings_.volume = engine_.GetVolume();
    settings_.mode = playlist_.Mode();
    if (lyricsWindow_) {
        const RECT rect = lyricsWindow_->GetRect();
        if (rect.right > rect.left && rect.bottom > rect.top) {
            settings_.lyricsX = rect.left;
            settings_.lyricsY = rect.top;
            settings_.hasLyricsPosition = true;
        }
        settings_.lyricsLocked = lyricsWindow_->Locked();
    }
    settings_.Save(window_);
    PlaylistStore::Save(playlist_);
}

void MainWindow::OnPlayerEvent(WPARAM type, LPARAM data) {
    switch (static_cast<PlayerEventType>(type)) {
    case PlayerEventType::LoadedMetadata:
    case PlayerEventType::CanPlay:
    case PlayerEventType::DurationChanged:
        durationMs_ = data > 0 ? static_cast<long long>(data) : engine_.GetDurationMs();
        loading_ = false;
        if (durationMs_ > 0 && playlist_.CurrentIndex() >= 0) {
            if (Track* track = playlist_.MutableAt(static_cast<size_t>(playlist_.CurrentIndex()))) {
                track->durationMs = durationMs_;
            }
            if (playlistWindow_) {
                playlistWindow_->Refresh();
            }
        }
        if (durationMs_ > 0 && !playing_) {
            SetStatus(L"就绪");
        }
        InvalidateRect(window_, nullptr, FALSE);
        break;

    case PlayerEventType::Playing:
        playing_ = true;
        loading_ = false;
        StartTimer();
        UpdatePlaybackStatus();
        UpdateLyricsPosition();
        InvalidateRect(window_, nullptr, FALSE);
        if (playlistWindow_) {
            playlistWindow_->Refresh();
        }
        break;

    case PlayerEventType::Paused:
        playing_ = false;
        StopTimer();
        UpdatePlaybackStatus();
        UpdateLyricsPosition();
        InvalidateRect(window_, nullptr, FALSE);
        break;

    case PlayerEventType::Ended:
        OnEnded();
        break;

    case PlayerEventType::Error:
        OnPlayerError(data);
        break;
    }
}

void MainWindow::OnEnded() {
    playing_ = false;
    StopTimer();
    const int next = playlist_.NextIndex(true);
    if (next >= 0) {
        PlayIndex(next);
    } else {
        positionMs_ = durationMs_;
        SetStatus(L"播放结束");
        InvalidateRect(window_, nullptr, TRUE);
    }
}

void MainWindow::OnPlayerError(LPARAM code) {
    playing_ = false;
    loading_ = false;
    StopTimer();
    std::wstring message = L"无法播放：";
    switch (static_cast<int>(code)) {
    case MF_MEDIA_ENGINE_ERR_ABORTED:
        message += L"播放被中止";
        break;
    case MF_MEDIA_ENGINE_ERR_NETWORK:
        message += L"网络连接失败";
        break;
    case MF_MEDIA_ENGINE_ERR_DECODE:
        message += L"文件损坏或解码失败";
        break;
    case MF_MEDIA_ENGINE_ERR_SRC_NOT_SUPPORTED:
        message += L"系统缺少该格式的解码器";
        break;
    case MF_MEDIA_ENGINE_ERR_ENCRYPTED:
        message += L"不支持加密内容";
        break;
    default:
        message += L"未知错误";
        break;
    }
    SetStatus(message);
    MessageBoxW(window_, message.c_str(), L"WxMusic", MB_OK | MB_ICONWARNING);
    InvalidateRect(window_, nullptr, TRUE);
}

void MainWindow::OnTimer() {
    if (!playing_) {
        StopTimer();
        return;
    }
    positionMs_ = engine_.GetPositionMs();
    const long long duration = engine_.GetDurationMs();
    if (duration > 0) {
        durationMs_ = duration;
    }
    UpdateLyricsPosition();
    RECT progress = progressRowRect_;
    InvalidateRect(window_, &progress, FALSE);
}

void MainWindow::OnDropFiles(HDROP drop) {
    const UINT count = DragQueryFileW(drop, 0xFFFFFFFF, nullptr, 0);
    std::vector<std::wstring> paths;
    for (UINT i = 0; i < count; ++i) {
        const UINT length = DragQueryFileW(drop, i, nullptr, 0);
        if (length == 0) {
            continue;
        }
        std::wstring path(length + 1, L'\0');
        DragQueryFileW(drop, i, path.data(), length + 1);
        path.resize(length);
        paths.push_back(std::move(path));
    }
    DragFinish(drop);
    OpenPaths(paths, playlist_.Empty());
}

void MainWindow::OnCommand(int id) {
    switch (id) {
    case IDM_FILE_OPEN:
        OpenFileDialog(false);
        break;
    case IDM_FILE_SET_DEFAULT:
        SetDefaultPlayer();
        break;
    case IDM_FILE_EXIT:
        SendMessageW(window_, WM_CLOSE, 0, 0);
        break;
    case IDM_PLAY_PLAYPAUSE:
        TogglePlay();
        break;
    case IDM_PLAY_STOP:
        StopPlayback();
        break;
    case IDM_PLAY_PREV:
        PrevTrack();
        break;
    case IDM_PLAY_NEXT:
        NextTrack();
        break;
    case IDM_PLAY_VOLUME_UP:
        AdjustVolume(5);
        break;
    case IDM_PLAY_VOLUME_DOWN:
        AdjustVolume(-5);
        break;
    case IDM_PLAY_MUTE:
        ToggleMute();
        break;
    case IDM_MODE_ORDER:
    case IDM_MODE_LOOP:
    case IDM_MODE_RANDOM:
    case IDM_MODE_SINGLE:
        SetMode(id - IDM_MODE_ORDER);
        break;
    case IDM_VIEW_PLAYLIST:
        TogglePlaylistWindow();
        break;
    case IDM_VIEW_LYRICS:
        ToggleLyrics();
        break;
    case IDM_VIEW_TOPMOST:
        ToggleTopMost();
        break;
    case IDM_HELP_ABOUT:
        ShowAbout();
        break;
    default:
        break;
    }
}

void MainWindow::OnCopyData(const COPYDATASTRUCT* data) {
    if (!data || data->dwData != kCopyDataMagic || !data->lpData || data->cbData < sizeof(wchar_t)) {
        return;
    }
    const wchar_t* text = static_cast<const wchar_t*>(data->lpData);
    const size_t maxChars = data->cbData / sizeof(wchar_t);
    const size_t length = wcsnlen(text, maxChars);
    if (length > 0) {
        OpenPaths({std::wstring(text, length)}, true);
    }
}

void MainWindow::OpenFromCommandLine(const std::wstring& commandLine) {
    if (commandLine.empty()) {
        return;
    }
    int argc = 0;
    LPWSTR* argv = CommandLineToArgvW(commandLine.c_str(), &argc);
    if (!argv) {
        return;
    }
    std::vector<std::wstring> paths;
    for (int i = 1; i < argc; ++i) {
        if (argv[i] && argv[i][0] != L'-') {
            paths.emplace_back(argv[i]);
        }
    }
    LocalFree(argv);
    if (!paths.empty()) {
        OpenPaths(paths, true);
    }
}

void MainWindow::HandleCopyData(const std::wstring& path) {
    if (!path.empty()) {
        OpenPaths({path}, true);
    }
}

LRESULT CALLBACK MainWindow::WndProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam) {
    MainWindow* self = reinterpret_cast<MainWindow*>(GetWindowLongPtrW(window, GWLP_USERDATA));
    if (message == WM_NCCREATE) {
        auto* create = reinterpret_cast<CREATESTRUCTW*>(lParam);
        self = static_cast<MainWindow*>(create->lpCreateParams);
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

LRESULT MainWindow::HandleMessage(UINT message, WPARAM wParam, LPARAM lParam) {
    switch (message) {
    case WM_CREATE:
        return 0;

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
        Paint(memory, client);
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
        OnCommand(LOWORD(wParam));
        return 0;

    case WM_INITMENUPOPUP:
        UpdateMenuChecks();
        return 0;

    case WM_APP_PLAYER_EVENT:
        OnPlayerEvent(wParam, lParam);
        return 0;

    case WM_APP_COVER_READY: {
        HBITMAP bitmap = reinterpret_cast<HBITMAP>(lParam);
        if (!bitmap) {
            return 0;
        }
        const int generation = static_cast<int>(wParam);
        if (generation != coverGeneration_ || !window_) {
            DeleteObject(bitmap);
            return 0;
        }
        if (coverBitmap_) {
            DeleteObject(coverBitmap_);
        }
        coverBitmap_ = bitmap;
        InvalidateRect(window_, &coverRect_, FALSE);
        return 0;
    }

    case WM_TIMER:
        if (wParam == kProgressTimer) {
            OnTimer();
        }
        return 0;

    case WM_DROPFILES:
        OnDropFiles(reinterpret_cast<HDROP>(wParam));
        return 0;

    case WM_COPYDATA:
        OnCopyData(reinterpret_cast<const COPYDATASTRUCT*>(lParam));
        return TRUE;

    case WM_MOUSEMOVE: {
        const POINT point{GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam)};
        if (draggingProgress_) {
            const int width = progressTrackRect_.right - progressTrackRect_.left;
            const int x = std::clamp<int>(point.x - progressTrackRect_.left, 0, width);
            dragPositionMs_ = width > 0 ? durationMs_ * x / width : 0;
            InvalidateRect(window_, &progressRowRect_, FALSE);
            return 0;
        }
        if (draggingVolume_ && showVolumeSlider_) {
            const int width = volumeSliderRect_.right - volumeSliderRect_.left;
            const int x = std::clamp<int>(point.x - volumeSliderRect_.left, 0, width);
            settings_.volume = width > 0 ? x * 100 / width : 0;
            engine_.SetVolume(settings_.volume);
            if (settings_.muted) {
                settings_.muted = false;
                engine_.SetMuted(false);
            }
            InvalidateRect(window_, nullptr, FALSE);
            return 0;
        }
        const int hit = HitTest(point);
        if (hit != hover_) {
            hover_ = hit;
            InvalidateRect(window_, nullptr, FALSE);
        }
        if (!trackingMouse_) {
            TRACKMOUSEEVENT track{};
            track.cbSize = sizeof(track);
            track.dwFlags = TME_LEAVE;
            track.hwndTrack = window_;
            TrackMouseEvent(&track);
            trackingMouse_ = true;
        }
        return 0;
    }

    case WM_MOUSELEAVE:
        trackingMouse_ = false;
        if (hover_ != ControlNone) {
            hover_ = ControlNone;
            InvalidateRect(window_, nullptr, FALSE);
        }
        return 0;

    case WM_LBUTTONDOWN: {
        SetFocus(window_);
        SetCapture(window_);
        const POINT point{GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam)};
        const int hit = HitTest(point);
        if (hit == ControlProgress) {
            draggingProgress_ = true;
            const int width = progressTrackRect_.right - progressTrackRect_.left;
            const int x = std::clamp<int>(point.x - progressTrackRect_.left, 0, width);
            dragPositionMs_ = width > 0 ? durationMs_ * x / width : 0;
            InvalidateRect(window_, &progressRowRect_, FALSE);
        } else if (hit == ControlVolumeSlider) {
            draggingVolume_ = true;
            const int width = volumeSliderRect_.right - volumeSliderRect_.left;
            const int x = std::clamp<int>(point.x - volumeSliderRect_.left, 0, width);
            settings_.volume = width > 0 ? x * 100 / width : 0;
            engine_.SetVolume(settings_.volume);
            if (settings_.muted) {
                settings_.muted = false;
                engine_.SetMuted(false);
            }
            InvalidateRect(window_, nullptr, FALSE);
        } else {
            pressed_ = hit;
            InvalidateRect(window_, nullptr, FALSE);
        }
        return 0;
    }

    case WM_LBUTTONUP: {
        const POINT point{GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam)};
        if (draggingProgress_) {
            draggingProgress_ = false;
            ReleaseCapture();
            SeekTo(dragPositionMs_);
            return 0;
        }
        if (draggingVolume_) {
            draggingVolume_ = false;
            ReleaseCapture();
            return 0;
        }
        const int hit = HitTest(point);
        const int pressed = pressed_;
        pressed_ = ControlNone;
        ReleaseCapture();
        if (pressed != ControlNone && pressed == hit) {
            switch (pressed) {
            case ControlPrev: PrevTrack(); break;
            case ControlPlayPause: TogglePlay(); break;
            case ControlNext: NextTrack(); break;
            case ControlVolumeButton: ToggleMute(); break;
            case ControlMode: CycleMode(); break;
            case ControlList: TogglePlaylistWindow(); break;
            case ControlLyrics:
                ToggleLyrics();
                break;
            default: break;
            }
        }
        InvalidateRect(window_, nullptr, FALSE);
        return 0;
    }

    case WM_MOUSEWHEEL: {
        const int delta = GET_WHEEL_DELTA_WPARAM(wParam);
        AdjustVolume(delta > 0 ? 5 : -5);
        return 0;
    }

    case WM_SETCURSOR:
        if (LOWORD(lParam) == HTCLIENT) {
            POINT point{};
            GetCursorPos(&point);
            ScreenToClient(window_, &point);
            const int hit = HitTest(point);
            SetCursor(LoadCursorW(nullptr, hit != ControlNone ? IDC_HAND : IDC_ARROW));
            return TRUE;
        }
        break;

    case WM_KEYDOWN: {
        const bool ctrl = (GetKeyState(VK_CONTROL) & 0x8000) != 0;
        if (ctrl && wParam == 'O') {
            OpenFileDialog(false);
            return 0;
        }
        if (ctrl && wParam == 'L') {
            TogglePlaylistWindow();
            return 0;
        }
        if (ctrl && wParam == 'D') {
            ToggleLyrics();
            return 0;
        }
        if (ctrl && wParam == VK_OEM_PERIOD) {
            StopPlayback();
            return 0;
        }
        if (ctrl && wParam == VK_LEFT) {
            PrevTrack();
            return 0;
        }
        if (ctrl && wParam == VK_RIGHT) {
            NextTrack();
            return 0;
        }
        switch (wParam) {
        case VK_SPACE:
            TogglePlay();
            return 0;
        case VK_LEFT:
            SeekTo(positionMs_ - 5000);
            return 0;
        case VK_RIGHT:
            SeekTo(positionMs_ + 5000);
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
        default:
            break;
        }
        break;
    }

    case WM_GETMINMAXINFO: {
        auto* info = reinterpret_cast<MINMAXINFO*>(lParam);
        RECT rect{0, 0, Scale(420), Scale(240)};
        AdjustWindowRectEx(
            &rect,
            static_cast<DWORD>(GetWindowLongPtrW(window_, GWL_STYLE)),
            TRUE,
            static_cast<DWORD>(GetWindowLongPtrW(window_, GWL_EXSTYLE)));
        info->ptMinTrackSize.x = rect.right - rect.left;
        info->ptMinTrackSize.y = rect.bottom - rect.top;
        return 0;
    }

    case WM_DPICHANGED: {
        const int newDpi = static_cast<int>(HIWORD(wParam));
        const bool changed = newDpi != dpi_;
        dpi_ = newDpi;
        CreateFonts();
        if (status_ && fontSmall_) {
            SendMessageW(status_, WM_SETFONT, reinterpret_cast<WPARAM>(fontSmall_), TRUE);
        }
        const RECT* suggested = reinterpret_cast<const RECT*>(lParam);
        if (changed && suggested) {
            SetWindowPos(
                window_, nullptr,
                suggested->left, suggested->top,
                suggested->right - suggested->left,
                suggested->bottom - suggested->top,
                SWP_NOZORDER | SWP_NOACTIVATE);
        }
        Layout();
        InvalidateRect(window_, nullptr, TRUE);
        return 0;
    }

    case WM_SETTINGCHANGE:
        if (lParam && wcscmp(reinterpret_cast<const wchar_t*>(lParam), L"ImmersiveColorSet") == 0) {
            DetectTheme();
            ApplyTheme();
        }
        return 0;

    case WM_CLOSE:
        SaveState();
        if (playlistWindow_) {
            playlistWindow_->Destroy();
        }
        if (lyricsWindow_) {
            lyricsWindow_->Destroy();
        }
        StopTimer();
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
