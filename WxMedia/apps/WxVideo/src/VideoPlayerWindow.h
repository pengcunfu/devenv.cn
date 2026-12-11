#pragma once

#include <windows.h>
#include <shellapi.h>

#include <string>

#include "wxui/Theme.h"
#include "wxvideo/VideoEngine.h"

class VideoPlayerWindow {
public:
    explicit VideoPlayerWindow(HINSTANCE instance);
    ~VideoPlayerWindow();

    VideoPlayerWindow(const VideoPlayerWindow&) = delete;
    VideoPlayerWindow& operator=(const VideoPlayerWindow&) = delete;

    bool Create();
    void Show(int command);
    void OpenFromCommandLine(const std::wstring& commandLine);
    void HandleCopyData(const std::wstring& path);
    HWND Hwnd() const { return window_; }
    static const wchar_t* ClassName();

private:
    static LRESULT CALLBACK WndProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam);
    static LRESULT CALLBACK VideoProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam);
    LRESULT HandleMessage(UINT message, WPARAM wParam, LPARAM lParam);

    HMENU BuildMenu();
    void CreateFonts();
    void DeleteFonts();
    void DetectTheme();
    void Layout();
    void SetStatus(const std::wstring& text);
    void UpdateTitle();
    void UpdateMenuChecks();
    void PaintControls(HDC dc, const RECT& client);

    int Dpi() const;
    int Scale(int value) const;
    RECT ContentRect() const;
    RECT ControlBarRect() const;
    RECT ProgressTrackRect() const;
    RECT LetterboxVideoRect(const RECT& area) const;

    void OpenFileDialog();
    void OpenPath(const std::wstring& path);
    void TogglePlayPause();
    void SeekBy(long long deltaMs);
    void AdjustVolume(int delta);
    void ToggleMute();
    void ToggleFullscreen();
    void SaveSettings();
    void SetDefaultPlayer();
    void ShowAbout();

    void OnVideoEvent(WPARAM type, LPARAM data);
    void OnCopyData(const COPYDATASTRUCT* data);
    void OnTimer();
    void OnDropFiles(HDROP drop);
    void SyncVideoSurface();

    std::wstring FormatTime(long long ms) const;
    std::wstring ErrorText(LPARAM code) const;

    HINSTANCE instance_ = nullptr;
    HWND window_ = nullptr;
    HWND video_ = nullptr;
    HWND status_ = nullptr;
    HMENU menu_ = nullptr;
    HFONT fontUi_ = nullptr;

    wxui::Theme theme_{};
    int dpi_ = 96;
    wxvideo::VideoEngine engine_;

    std::wstring path_;
    long long durationMs_ = 0;
    long long positionMs_ = 0;
    int volume_ = 100;
    bool muted_ = false;
    bool playing_ = false;
    bool draggingProgress_ = false;
    long long dragPositionMs_ = 0;

    bool fullscreen_ = false;
    bool controlsVisible_ = true;
    WINDOWPLACEMENT savedPlacement_{};
    DWORD savedStyle_ = 0;
    DWORD savedExStyle_ = 0;
};
