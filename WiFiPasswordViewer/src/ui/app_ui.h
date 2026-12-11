#pragma once

#include "core/wifi_types.h"

#include <atomic>
#include <mutex>
#include <string>
#include <thread>
#include <vector>

#include <windows.h>

// Native Win32 UI (Button / ListView / StatusBar / MessageBox / TaskDialog).
// Replaces the previous Dear ImGui + DirectX 11 self-drawn interface. The core
// layer (netsh / scanner / win_util) is unchanged; this class only consumes
// wifi_scanner.h and win_util.h.
class AppUI {
public:
    AppUI();
    ~AppUI();

    bool Initialize(HINSTANCE hInstance);
    int Run();
    void SetScreenshotMode(const std::wstring& path) {
        screenshot_mode_ = true;
        screenshot_path_ = path;
    }

private:
    // Worker thread -> UI thread notification (data is ready to render).
    enum : UINT { WM_APP_SCAN_COMPLETE = WM_APP + 1 };

    // Child control ids.
    enum : int { IDC_REFRESH = 101, IDC_EXPORT, IDC_LIST, IDC_STATUS };

    enum class PopupKind { None, NoProfiles, AdminWarning, Error };

    static LRESULT CALLBACK WndProc(HWND hwnd, UINT msg, WPARAM wParam, LPARAM lParam);

    // Setup.
    void RegisterWindowClass(HINSTANCE hInstance);
    bool CreateMainWindow(HINSTANCE hInstance);
    void CreateChildControls(HINSTANCE hInstance);
    void LayoutControls();
    HFONT CreateUiFont(int dpi);
    void ApplyFontRecursive(HWND hwnd, HFONT font);

    // DPI.
    int DpiOf(HWND hwnd) const;
    void HandleDpiChanged(UINT dpi, const RECT* suggested);

    // Scan lifecycle (scan runs on a background thread; UI work on the main one).
    void StartScan();
    void OnScanComplete();
    void RefillListView();

    // List interaction.
    void OnListDoubleClick();
    void OnListContextMenu(int screen_x, int screen_y);
    void CopyRowPassword(int row);
    void ToggleRowMask(int row);

    // Popups.
    void ShowPendingPopup();
    static const wchar_t* PopupTitleW(PopupKind kind);

    // Status bar / footer.
    void SetStatus(const std::wstring& s);
    std::wstring ComposeStatus();

    // Export (UI-independent, carried over from the previous version).
    void ExportProfiles();

    // Screenshot self-check (--screenshot <png>).
    bool CaptureClientToPng(const std::wstring& path);
    void OnScreenshotTimer();

    // Window/controls.
    HWND hwnd_ = nullptr;
    HWND btn_refresh_ = nullptr;
    HWND btn_export_ = nullptr;
    HWND list_ = nullptr;       // WC_LISTVIEW
    HWND status_ = nullptr;     // STATUSCLASSNAME
    HFONT font_ = nullptr;
    HINSTANCE hinstance_ = nullptr;
    int dpi_ = 96;

    // Shared data (guarded by data_mutex_).
    std::mutex data_mutex_;
    std::vector<WifiProfile> profiles_;
    std::vector<char> masked_;      // 1 = this row's password is masked (●●●)
    std::string last_error_;
    bool last_scan_ok_ = false;
    std::string export_message_;    // transient status after exporting

    std::atomic<bool> scanning_{false};
    std::thread scan_thread_;

    // Popup queued by the scan thread, shown on the UI thread.
    PopupKind popup_pending_ = PopupKind::None;
    std::string popup_text_;

    // Screenshot self-check.
    bool screenshot_mode_ = false;
    std::wstring screenshot_path_;
    UINT_PTR screenshot_timer_ = 0;
};
