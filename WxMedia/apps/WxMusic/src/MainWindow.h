#pragma once

#include <windows.h>
#include <shellapi.h>

#include <memory>
#include <string>
#include <vector>

#include "wxaudio/Lyrics.h"
#include "wxaudio/PlaylistModel.h"
#include "wxaudio/PlayerEngine.h"
#include "wxaudio/Settings.h"
#include "wxui/Dpi.h"
#include "wxui/Theme.h"

class DesktopLyricsWindow;
class PlaylistWindow;

class MainWindow {
public:
    explicit MainWindow(HINSTANCE instance);
    ~MainWindow();

    MainWindow(const MainWindow&) = delete;
    MainWindow& operator=(const MainWindow&) = delete;

    bool Create();
    void Show(int cmdShow);
    void OpenFromCommandLine(const std::wstring& commandLine);
    void HandleCopyData(const std::wstring& path);

    HWND Hwnd() const { return window_; }
    static const wchar_t* ClassName();

private:
    using Theme = wxui::Theme;

    enum Control {
        ControlNone = 0,
        ControlPrev,
        ControlPlayPause,
        ControlNext,
        ControlVolumeButton,
        ControlVolumeSlider,
        ControlMode,
        ControlList,
        ControlLyrics,
        ControlProgress
    };

    static LRESULT CALLBACK WndProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam);
    LRESULT HandleMessage(UINT message, WPARAM wParam, LPARAM lParam);

    HMENU BuildMenu();
    void CreateFonts();
    void DeleteFonts();
    void DetectTheme();
    void ApplyTheme();
    void CenterWindow();
    void Layout();
    int Dpi() const;
    int Scale(int value) const;
    RECT ContentRect() const;
    int HitTest(POINT point) const;
    void SetStatus(const std::wstring& text);
    void UpdateMenuChecks();

    void Paint(HDC dc, const RECT& client);
    void DrawCover(HDC dc);
    void DrawInfo(HDC dc);
    void DrawProgress(HDC dc);
    void DrawControls(HDC dc);
    void DrawTransport(HDC dc, const RECT& rect, Control control, bool hovered, bool pressed);
    void DrawSpeaker(HDC dc, const RECT& rect, bool hovered, bool pressed);
    void DrawVolumeSlider(HDC dc);
    void DrawTextButton(HDC dc, const RECT& rect, const wchar_t* text, Control control);
    void DrawListIcon(HDC dc, const RECT& rect, Control control);
    void DrawLyricsIcon(HDC dc, const RECT& rect, Control control);
    void DrawIconBackground(HDC dc, const RECT& rect, Control control) const;
    void FillRoundRect(HDC dc, const RECT& rect, COLORREF color, int radius) const;
    void DrawCenteredText(HDC dc, const RECT& rect, const std::wstring& text, HFONT font, COLORREF color, UINT flags = 0) const;

    void OpenFileDialog(bool append);
    void OpenPaths(const std::vector<std::wstring>& paths, bool replace);
    void PlayIndex(int index);
    void PlayCurrent();
    void TogglePlay();
    void StopPlayback();
    void NextTrack();
    void PrevTrack();
    void SeekTo(long long positionMs);
    void AdjustVolume(int delta);
    void ToggleMute();
    void CycleMode();
    void SetMode(int mode);
    void EnsurePlaylistWindow();
    void TogglePlaylistWindow();
    void ClearCover();
    void RequestCover();
    void LoadLyricsForCurrent();
    void UpdateLyricsPosition();
    void ToggleLyrics();
    void SetDefaultPlayer();
    void ShowAbout();
    void ToggleTopMost();
    void StartTimer();
    void StopTimer();
    void UpdatePlaybackStatus();
    void SaveState();

    void OnPlayerEvent(WPARAM type, LPARAM data);
    void OnEnded();
    void OnPlayerError(LPARAM code);
    void OnTimer();
    void OnDropFiles(HDROP drop);
    void OnCommand(int id);
    void OnCopyData(const COPYDATASTRUCT* data);

    HINSTANCE instance_ = nullptr;
    HWND window_ = nullptr;
    HWND status_ = nullptr;
    HMENU menu_ = nullptr;
    HMENU playMenu_ = nullptr;
    HMENU viewMenu_ = nullptr;

    PlayerEngine engine_;
    PlaylistModel playlist_;
    Settings settings_;
    std::unique_ptr<PlaylistWindow> playlistWindow_;
    std::unique_ptr<DesktopLyricsWindow> lyricsWindow_;
    Lyrics currentLyrics_;
    HBITMAP coverBitmap_ = nullptr;
    int coverGeneration_ = 0;

    HFONT fontUi_ = nullptr;
    HFONT fontTitle_ = nullptr;
    HFONT fontSmall_ = nullptr;
    HFONT fontIcon_ = nullptr;

    Theme theme_;
    bool dark_ = false;
    int dpi_ = 96;
    int hover_ = ControlNone;
    int pressed_ = ControlNone;
    bool draggingProgress_ = false;
    bool draggingVolume_ = false;
    bool playing_ = false;
    bool loading_ = false;
    bool alwaysOnTop_ = false;
    bool showVolumeSlider_ = true;
    bool trackingMouse_ = false;
    UINT_PTR timer_ = 0;

    long long positionMs_ = 0;
    long long durationMs_ = 0;
    long long dragPositionMs_ = 0;
    std::wstring loadedSource_;

    RECT coverRect_{};
    RECT titleRect_{};
    RECT subtitleRect_{};
    RECT progressRowRect_{};
    RECT progressTrackRect_{};
    RECT timeLeftRect_{};
    RECT timeRightRect_{};
    RECT prevRect_{};
    RECT playRect_{};
    RECT nextRect_{};
    RECT volumeButtonRect_{};
    RECT volumeSliderRect_{};
    RECT modeRect_{};
    RECT listRect_{};
    RECT lyricsRect_{};
};
