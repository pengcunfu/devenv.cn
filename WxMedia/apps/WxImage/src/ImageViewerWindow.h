#pragma once

#include <windows.h>

#include <string>
#include <vector>

#include "wxui/Theme.h"

class ImageViewerWindow {
public:
    explicit ImageViewerWindow(HINSTANCE instance);
    ~ImageViewerWindow();

    ImageViewerWindow(const ImageViewerWindow&) = delete;
    ImageViewerWindow& operator=(const ImageViewerWindow&) = delete;

    bool Create();
    void Show(int command);
    void OpenFromCommandLine(const std::wstring& commandLine);
    void HandleCopyData(const std::wstring& path);
    HWND Hwnd() const { return window_; }
    static const wchar_t* ClassName();

private:
    static LRESULT CALLBACK WndProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam);
    LRESULT HandleMessage(UINT message, WPARAM wParam, LPARAM lParam);

    HMENU BuildMenu();
    void CreateFonts();
    void DeleteFonts();
    void DetectTheme();
    void Layout();
    void SetStatus(const std::wstring& text);
    void UpdateStatus();
    void UpdateMenuChecks();

    void Paint(HDC dc, const RECT& client);
    RECT ImageRect() const;
    RECT ContentRect() const;
    int Dpi() const;
    int Scale(int value) const;

    void OpenFileDialog();
    void OpenFolderDialog();
    void OpenPath(const std::wstring& path);
    void OpenFolder(const std::wstring& folder);
    void RequestDecode();
    void NextImage(bool manual);
    void PrevImage(bool manual);
    void ZoomAt(POINT point, double factor);
    void FitWindow();
    void ActualSize();
    void RotateImage(int quarters);
    void ToggleFullscreen();
    void ToggleSlideshow();
    void StartSlideshow();
    void StopSlideshow();
    void ResetSlideshow();
    void SetDefaultViewer();
    void ShowAbout();
    void SaveSettings();

    void OnImageReady(WPARAM generation, LPARAM data);
    void OnCopyData(const COPYDATASTRUCT* data);
    void OnTimer();

    HINSTANCE instance_ = nullptr;
    HWND window_ = nullptr;
    HWND status_ = nullptr;
    HMENU menu_ = nullptr;
    HMENU viewMenu_ = nullptr;
    HMENU navMenu_ = nullptr;
    HFONT fontUi_ = nullptr;

    wxui::Theme theme_{};
    int dpi_ = 96;

    std::wstring folder_;
    std::vector<std::wstring> files_;
    int index_ = -1;
    int rotation_ = 0;
    int generation_ = 0;

    HBITMAP image_ = nullptr;
    int imageWidth_ = 0;
    int imageHeight_ = 0;
    double zoom_ = 1.0;
    bool fitMode_ = true;
    double panX_ = 0.0;
    double panY_ = 0.0;
    bool dragging_ = false;
    POINT dragStart_{};
    double dragPanX_ = 0.0;
    double dragPanY_ = 0.0;
    bool trackingMouse_ = false;

    bool fullscreen_ = false;
    bool slideshow_ = false;
    WINDOWPLACEMENT savedPlacement_{};
    DWORD savedStyle_ = 0;
    DWORD savedExStyle_ = 0;
    RECT savedRect_{};
};
