#include "ImageViewerWindow.h"

#include <windows.h>
#include <windowsx.h>
#include <commctrl.h>
#include <shellapi.h>
#include <shobjidl.h>
#include <shlwapi.h>

#include <algorithm>
#include <cmath>
#include <cstdio>
#include <cwchar>
#include <filesystem>
#include <memory>
#include <string>
#include <thread>
#include <vector>

#include "resource.h"
#include "wxcore/ComPtr.h"
#include "wxcore/FileAssociation.h"
#include "wxcore/Messages.h"
#include "wxcore/WindowPlacement.h"
#include "wximage/ImageLoader.h"
#include "wxui/Dpi.h"
#include "wxui/Theme.h"

namespace {

constexpr wchar_t kWindowClass[] = L"WxImageMainWindow";
constexpr wchar_t kSettingsKey[] = L"Software\\WxImage\\Viewer";
constexpr int kStatusId = 200;
constexpr UINT_PTR kSlideshowTimer = 1;
constexpr UINT WM_APP_IMAGE_READY = WM_APP + 10;

const wxcore::AssociationFormat kImageFormats[] = {
    {L".jpg",  L"WxImage.jpg",  L"JPEG 图像",  L"image/jpeg", 2},
    {L".jpeg", L"WxImage.jpeg", L"JPEG 图像",  L"image/jpeg", 2},
    {L".jfif", L"WxImage.jfif", L"JPEG 图像",  L"image/jpeg", 2},
    {L".png",  L"WxImage.png",  L"PNG 图像",   L"image/png",  3},
    {L".bmp",  L"WxImage.bmp",  L"BMP 图像",   L"image/bmp",  5},
    {L".gif",  L"WxImage.gif",  L"GIF 图像",   L"image/gif",  4},
    {L".tif",  L"WxImage.tif",  L"TIFF 图像",  L"image/tiff", 7},
    {L".tiff", L"WxImage.tiff", L"TIFF 图像",  L"image/tiff", 7},
    {L".webp", L"WxImage.webp", L"WebP 图像",  L"image/webp", 6},
    {L".ico",  L"WxImage.ico",  L"图标文件",   L"image/x-icon", 8},
};

const wxcore::AssociationApp kImageApp{
    L"WxImage",
    L"WxImage.exe",
    L"WxImage 图片查看器",
    L"image",
    kImageFormats,
    _countof(kImageFormats)};

std::wstring FileName(const std::wstring& path) {
    return std::filesystem::path(path).filename().wstring();
}

std::wstring FormatPercent(double zoom) {
    wchar_t buffer[32] = {};
    swprintf(buffer, 32, L"%d%%", static_cast<int>(std::lround(zoom * 100.0)));
    return buffer;
}

} // namespace

ImageViewerWindow::ImageViewerWindow(HINSTANCE instance) : instance_(instance) {
}

ImageViewerWindow::~ImageViewerWindow() {
    StopSlideshow();
    if (image_) {
        DeleteObject(image_);
        image_ = nullptr;
    }
    DeleteFonts();
}

const wchar_t* ImageViewerWindow::ClassName() {
    return kWindowClass;
}

int ImageViewerWindow::Dpi() const {
    return wxui::GetDpi(window_);
}

int ImageViewerWindow::Scale(int value) const {
    return wxui::Scale(value, dpi_);
}

bool ImageViewerWindow::Create() {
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

    menu_ = BuildMenu();

    int width = Scale(960);
    int height = Scale(680);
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
        0, kWindowClass, L"WxImage",
        WS_OVERLAPPEDWINDOW,
        x, y, width, height,
        nullptr, menu_, instance_, this);
    if (!window_) {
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

    DragAcceptFiles(window_, TRUE);
    Layout();
    SetStatus(L"打开图片或拖入文件");
    UpdateMenuChecks();
    return true;
}

void ImageViewerWindow::Show(int command) {
    if (!window_) {
        return;
    }
    ShowWindow(window_, command);
    UpdateWindow(window_);
    SetFocus(window_);
}

HMENU ImageViewerWindow::BuildMenu() {
    HMENU fileMenu = CreatePopupMenu();
    AppendMenuW(fileMenu, MF_STRING, IDM_FILE_OPEN, L"打开图片(&O)...\tCtrl+O");
    AppendMenuW(fileMenu, MF_STRING, IDM_FILE_OPEN_FOLDER, L"打开文件夹(&F)...\tCtrl+Shift+O");
    AppendMenuW(fileMenu, MF_STRING, IDM_FILE_SET_DEFAULT, L"设为默认图片查看器(&D)...");
    AppendMenuW(fileMenu, MF_SEPARATOR, 0, nullptr);
    AppendMenuW(fileMenu, MF_STRING, IDM_FILE_EXIT, L"退出(&X)\tAlt+F4");

    viewMenu_ = CreatePopupMenu();
    AppendMenuW(viewMenu_, MF_STRING, IDM_VIEW_FIT, L"适应窗口(&F)\tCtrl+0");
    AppendMenuW(viewMenu_, MF_STRING, IDM_VIEW_ACTUAL, L"原始大小(&A)\tCtrl+1");
    AppendMenuW(viewMenu_, MF_STRING, IDM_VIEW_ZOOM_IN, L"放大(&I)\tCtrl++");
    AppendMenuW(viewMenu_, MF_STRING, IDM_VIEW_ZOOM_OUT, L"缩小(&O)\tCtrl+-");
    AppendMenuW(viewMenu_, MF_SEPARATOR, 0, nullptr);
    AppendMenuW(viewMenu_, MF_STRING, IDM_VIEW_ROTATE_LEFT, L"向左旋转(&L)\tShift+R");
    AppendMenuW(viewMenu_, MF_STRING, IDM_VIEW_ROTATE_RIGHT, L"向右旋转(&R)\tR");
    AppendMenuW(viewMenu_, MF_SEPARATOR, 0, nullptr);
    AppendMenuW(viewMenu_, MF_STRING, IDM_VIEW_FULLSCREEN, L"全屏(&U)\tF11");
    AppendMenuW(viewMenu_, MF_STRING, IDM_VIEW_SLIDESHOW, L"幻灯片(&S)\tSpace");

    navMenu_ = CreatePopupMenu();
    AppendMenuW(navMenu_, MF_STRING, IDM_NAV_PREV, L"上一张(&P)\tLeft");
    AppendMenuW(navMenu_, MF_STRING, IDM_NAV_NEXT, L"下一张(&N)\tRight");

    HMENU helpMenu = CreatePopupMenu();
    AppendMenuW(helpMenu, MF_STRING, IDM_HELP_ABOUT, L"关于(&A)...");

    HMENU menu = CreateMenu();
    AppendMenuW(menu, MF_POPUP, reinterpret_cast<UINT_PTR>(fileMenu), L"文件(&F)");
    AppendMenuW(menu, MF_POPUP, reinterpret_cast<UINT_PTR>(viewMenu_), L"查看(&V)");
    AppendMenuW(menu, MF_POPUP, reinterpret_cast<UINT_PTR>(navMenu_), L"浏览(&N)");
    AppendMenuW(menu, MF_POPUP, reinterpret_cast<UINT_PTR>(helpMenu), L"帮助(&H)");
    return menu;
}

void ImageViewerWindow::CreateFonts() {
    DeleteFonts();
    fontUi_ = CreateFontW(
        -MulDiv(10, dpi_, 72), 0, 0, 0, FW_NORMAL, FALSE, FALSE, FALSE,
        DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS,
        CLEARTYPE_QUALITY, DEFAULT_PITCH, L"Segoe UI");
}

void ImageViewerWindow::DeleteFonts() {
    if (fontUi_) {
        DeleteObject(fontUi_);
        fontUi_ = nullptr;
    }
}

void ImageViewerWindow::DetectTheme() {
    theme_ = wxui::DetectTheme();
}

RECT ImageViewerWindow::ContentRect() const {
    RECT client{};
    GetClientRect(window_, &client);
    if (status_ && IsWindowVisible(status_)) {
        RECT status{};
        GetWindowRect(status_, &status);
        POINT points[2] = {{status.left, status.top}, {status.right, status.bottom}};
        MapWindowPoints(HWND_DESKTOP, window_, points, 2);
        client.bottom = std::max<LONG>(0, points[0].y);
    }
    return client;
}

RECT ImageViewerWindow::ImageRect() const {
    if (!image_ || imageWidth_ <= 0 || imageHeight_ <= 0) {
        return RECT{0, 0, 0, 0};
    }

    const RECT client = ContentRect();
    const double clientWidth = static_cast<double>(client.right);
    const double clientHeight = static_cast<double>(client.bottom);
    if (clientWidth <= 1.0 || clientHeight <= 1.0) {
        return RECT{0, 0, 0, 0};
    }

    double zoom = zoom_;
    if (fitMode_) {
        const double fit = std::min(clientWidth / imageWidth_, clientHeight / imageHeight_);
        zoom = std::min(1.0, fit);
    }
    if (zoom <= 0.0) {
        zoom = 1.0;
    }

    const double drawWidth = imageWidth_ * zoom;
    const double drawHeight = imageHeight_ * zoom;
    double panX = panX_;
    double panY = panY_;
    if (drawWidth <= clientWidth) {
        panX = 0.0;
    } else {
        const double limit = (drawWidth - clientWidth) / 2.0;
        panX = std::clamp(panX, -limit, limit);
    }
    if (drawHeight <= clientHeight) {
        panY = 0.0;
    } else {
        const double limit = (drawHeight - clientHeight) / 2.0;
        panY = std::clamp(panY, -limit, limit);
    }

    const int left = static_cast<int>((clientWidth - drawWidth) / 2.0 + panX);
    const int top = static_cast<int>((clientHeight - drawHeight) / 2.0 + panY);
    return RECT{left, top, left + static_cast<int>(drawWidth), top + static_cast<int>(drawHeight)};
}

void ImageViewerWindow::Layout() {
    if (!window_) {
        return;
    }
    if (status_) {
        SendMessageW(status_, WM_SIZE, 0, 0);
    }
    if (image_ && status_) {
        UpdateStatus();
    }
    InvalidateRect(window_, nullptr, FALSE);
}

void ImageViewerWindow::SetStatus(const std::wstring& text) {
    if (status_) {
        SendMessageW(status_, SB_SETTEXTW, 0, reinterpret_cast<LPARAM>(text.c_str()));
    }
}

void ImageViewerWindow::UpdateStatus() {
    if (files_.empty() || index_ < 0 || index_ >= static_cast<int>(files_.size())) {
        SetStatus(L"打开图片或拖入文件");
        return;
    }

    const std::wstring name = FileName(files_[static_cast<size_t>(index_)]);
    if (!image_) {
        SetStatus(L"正在加载：" + name);
        return;
    }

    const RECT rect = ImageRect();
    const double zoom = imageWidth_ > 0
        ? static_cast<double>(rect.right - rect.left) / static_cast<double>(imageWidth_)
        : 0.0;
    std::wstring status = name + L"    " +
        std::to_wstring(imageWidth_) + L"×" + std::to_wstring(imageHeight_) +
        L"    " + FormatPercent(zoom) +
        L"    " + std::to_wstring(index_ + 1) + L"/" + std::to_wstring(files_.size());
    SetStatus(status);
}

void ImageViewerWindow::UpdateMenuChecks() {
    if (!menu_) {
        return;
    }
    const bool hasImages = files_.size() > 1;
    EnableMenuItem(navMenu_, IDM_NAV_PREV, MF_BYCOMMAND | (hasImages ? MF_ENABLED : MF_GRAYED));
    EnableMenuItem(navMenu_, IDM_NAV_NEXT, MF_BYCOMMAND | (hasImages ? MF_ENABLED : MF_GRAYED));
    CheckMenuItem(viewMenu_, IDM_VIEW_FIT, MF_BYCOMMAND | (fitMode_ ? MF_CHECKED : MF_UNCHECKED));
    CheckMenuItem(viewMenu_, IDM_VIEW_ACTUAL, MF_BYCOMMAND | (!fitMode_ && std::abs(zoom_ - 1.0) < 0.001 ? MF_CHECKED : MF_UNCHECKED));
    CheckMenuItem(viewMenu_, IDM_VIEW_FULLSCREEN, MF_BYCOMMAND | (fullscreen_ ? MF_CHECKED : MF_UNCHECKED));
    CheckMenuItem(viewMenu_, IDM_VIEW_SLIDESHOW, MF_BYCOMMAND | (slideshow_ ? MF_CHECKED : MF_UNCHECKED));
}

void ImageViewerWindow::Paint(HDC dc, const RECT& client) {
    HBRUSH background = CreateSolidBrush(theme_.background);
    FillRect(dc, &client, background);
    DeleteObject(background);

    if (!image_) {
        SetBkMode(dc, TRANSPARENT);
        SetTextColor(dc, theme_.secondary);
        HGDIOBJ oldFont = fontUi_ ? SelectObject(dc, fontUi_) : nullptr;
        RECT textRect = client;
        DrawTextW(dc, L"打开图片或拖入文件", -1, &textRect,
                  DT_CENTER | DT_VCENTER | DT_SINGLELINE | DT_NOPREFIX);
        if (oldFont) {
            SelectObject(dc, oldFont);
        }
        return;
    }

    const RECT imageRect = ImageRect();
    const int width = imageRect.right - imageRect.left;
    const int height = imageRect.bottom - imageRect.top;
    if (width <= 0 || height <= 0) {
        return;
    }

    HDC memory = CreateCompatibleDC(dc);
    HGDIOBJ oldBitmap = SelectObject(memory, image_);
    BLENDFUNCTION blend{};
    blend.BlendOp = AC_SRC_OVER;
    blend.SourceConstantAlpha = 255;
    blend.AlphaFormat = AC_SRC_ALPHA;
    AlphaBlend(
        dc, imageRect.left, imageRect.top, width, height,
        memory, 0, 0, imageWidth_, imageHeight_, blend);
    SelectObject(memory, oldBitmap);
    DeleteDC(memory);
}

void ImageViewerWindow::OpenFileDialog() {
    ComPtr<IFileOpenDialog> dialog;
    if (FAILED(CoCreateInstance(
            CLSID_FileOpenDialog, nullptr, CLSCTX_INPROC_SERVER,
            IID_PPV_ARGS(dialog.GetAddressOf()))) ||
        !dialog) {
        return;
    }

    DWORD options = 0;
    dialog->GetOptions(&options);
    dialog->SetOptions(options | FOS_FILEMUSTEXIST | FOS_FORCEFILESYSTEM);
    dialog->SetTitle(L"打开图片");
    COMDLG_FILTERSPEC filters[] = {
        {L"图像文件", L"*.jpg;*.jpeg;*.jfif;*.png;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.ico"},
        {L"所有文件", L"*.*"}};
    dialog->SetFileTypes(static_cast<UINT>(_countof(filters)), filters);

    if (FAILED(dialog->Show(window_))) {
        return;
    }

    ComPtr<IShellItem> item;
    if (FAILED(dialog->GetResult(item.GetAddressOf())) || !item) {
        return;
    }
    PWSTR path = nullptr;
    if (SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH, &path)) && path) {
        OpenPath(path);
        CoTaskMemFree(path);
    }
}

void ImageViewerWindow::OpenFolderDialog() {
    ComPtr<IFileOpenDialog> dialog;
    if (FAILED(CoCreateInstance(
            CLSID_FileOpenDialog, nullptr, CLSCTX_INPROC_SERVER,
            IID_PPV_ARGS(dialog.GetAddressOf()))) ||
        !dialog) {
        return;
    }

    DWORD options = 0;
    dialog->GetOptions(&options);
    dialog->SetOptions(options | FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM);
    dialog->SetTitle(L"打开图片文件夹");

    if (FAILED(dialog->Show(window_))) {
        return;
    }

    ComPtr<IShellItem> item;
    if (FAILED(dialog->GetResult(item.GetAddressOf())) || !item) {
        return;
    }
    PWSTR path = nullptr;
    if (SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH, &path)) && path) {
        OpenFolder(path);
        CoTaskMemFree(path);
    }
}

void ImageViewerWindow::OpenPath(const std::wstring& path) {
    if (path.empty()) {
        return;
    }
    std::error_code error;
    const std::filesystem::path absolute = std::filesystem::absolute(path, error);
    if (error || !std::filesystem::exists(absolute)) {
        SetStatus(L"文件不存在");
        return;
    }

    StopSlideshow();
    folder_ = absolute.parent_path().wstring();
    files_ = wximage::ScanFolder(folder_);
    index_ = -1;
    for (size_t i = 0; i < files_.size(); ++i) {
        if (_wcsicmp(files_[i].c_str(), absolute.wstring().c_str()) == 0) {
            index_ = static_cast<int>(i);
            break;
        }
    }
    if (index_ < 0) {
        files_.insert(files_.begin(), absolute.wstring());
        index_ = 0;
    }

    rotation_ = 0;
    fitMode_ = true;
    zoom_ = 1.0;
    panX_ = panY_ = 0.0;
    SetWindowTextW(window_, (FileName(absolute.wstring()) + L" - WxImage").c_str());
    RequestDecode();
    UpdateMenuChecks();
}

void ImageViewerWindow::OpenFolder(const std::wstring& folder) {
    std::error_code absoluteError;
    const std::filesystem::path absolute = std::filesystem::absolute(folder, absoluteError);
    const std::wstring folderPath = absoluteError ? folder : absolute.wstring();
    const std::vector<std::wstring> files = wximage::ScanFolder(folderPath);
    if (files.empty()) {
        SetStatus(L"该文件夹没有支持的图片");
        return;
    }
    StopSlideshow();
    folder_ = folderPath;
    files_ = files;
    index_ = 0;
    rotation_ = 0;
    fitMode_ = true;
    zoom_ = 1.0;
    panX_ = panY_ = 0.0;
    RequestDecode();
    UpdateMenuChecks();
}

void ImageViewerWindow::RequestDecode() {
    if (files_.empty() || index_ < 0 || index_ >= static_cast<int>(files_.size())) {
        return;
    }

    ++generation_;
    const int generation = generation_;
    const int rotation = rotation_;
    const std::wstring path = files_[static_cast<size_t>(index_)];
    HWND window = window_;
    SetStatus(L"正在加载：" + FileName(path));

    std::thread([window, path, rotation, generation]() {
        const HRESULT com = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
        auto* result = new wximage::DecodedImage();
        wximage::Decode(path, rotation, *result);
        if (SUCCEEDED(com)) {
            CoUninitialize();
        }
        if (!PostMessageW(window, WM_APP_IMAGE_READY,
                          static_cast<WPARAM>(generation),
                          reinterpret_cast<LPARAM>(result))) {
            if (result->bitmap) {
                DeleteObject(result->bitmap);
            }
            delete result;
        }
    }).detach();
}

void ImageViewerWindow::OnImageReady(WPARAM generation, LPARAM data) {
    std::unique_ptr<wximage::DecodedImage> result(reinterpret_cast<wximage::DecodedImage*>(data));
    if (!result) {
        return;
    }
    if (static_cast<int>(generation) != generation_) {
        if (result->bitmap) {
            DeleteObject(result->bitmap);
        }
        return;
    }

    if (!result->ok) {
        if (image_) {
            DeleteObject(image_);
            image_ = nullptr;
            imageWidth_ = imageHeight_ = 0;
        }
        SetStatus(L"无法打开图片：" + result->error);
        InvalidateRect(window_, nullptr, TRUE);
        return;
    }

    if (image_) {
        DeleteObject(image_);
    }
    image_ = result->bitmap;
    result->bitmap = nullptr;
    imageWidth_ = result->width;
    imageHeight_ = result->height;
    fitMode_ = true;
    zoom_ = 1.0;
    panX_ = panY_ = 0.0;
    UpdateStatus();
    UpdateMenuChecks();
    InvalidateRect(window_, nullptr, TRUE);
}

void ImageViewerWindow::NextImage(bool manual) {
    if (files_.empty()) {
        return;
    }
    index_ = (index_ + 1) % static_cast<int>(files_.size());
    rotation_ = 0;
    fitMode_ = true;
    panX_ = panY_ = 0.0;
    SetWindowTextW(window_, (FileName(files_[static_cast<size_t>(index_)]) + L" - WxImage").c_str());
    RequestDecode();
    if (manual) {
        ResetSlideshow();
    }
}

void ImageViewerWindow::PrevImage(bool manual) {
    if (files_.empty()) {
        return;
    }
    index_ = (index_ - 1 + static_cast<int>(files_.size())) % static_cast<int>(files_.size());
    rotation_ = 0;
    fitMode_ = true;
    panX_ = panY_ = 0.0;
    SetWindowTextW(window_, (FileName(files_[static_cast<size_t>(index_)]) + L" - WxImage").c_str());
    RequestDecode();
    if (manual) {
        ResetSlideshow();
    }
}

void ImageViewerWindow::ZoomAt(POINT point, double factor) {
    if (!image_) {
        return;
    }
    const RECT oldRect = ImageRect();
    const int oldWidth = oldRect.right - oldRect.left;
    if (oldWidth <= 0) {
        return;
    }
    const double oldZoom = static_cast<double>(oldWidth) / imageWidth_;
    const double imageX = (point.x - oldRect.left) / oldZoom;
    const double imageY = (point.y - oldRect.top) / oldZoom;
    const double newZoom = std::clamp(oldZoom * factor, 0.05, 20.0);

    const RECT client = ContentRect();
    const double newWidth = imageWidth_ * newZoom;
    const double newHeight = imageHeight_ * newZoom;
    panX_ = (point.x - imageX * newZoom) - (client.right - newWidth) / 2.0;
    panY_ = (point.y - imageY * newZoom) - (client.bottom - newHeight) / 2.0;
    zoom_ = newZoom;
    fitMode_ = false;
    UpdateStatus();
    UpdateMenuChecks();
    InvalidateRect(window_, nullptr, FALSE);
}

void ImageViewerWindow::FitWindow() {
    fitMode_ = true;
    zoom_ = 1.0;
    panX_ = panY_ = 0.0;
    UpdateStatus();
    UpdateMenuChecks();
    InvalidateRect(window_, nullptr, TRUE);
}

void ImageViewerWindow::ActualSize() {
    fitMode_ = false;
    zoom_ = 1.0;
    panX_ = panY_ = 0.0;
    UpdateStatus();
    UpdateMenuChecks();
    InvalidateRect(window_, nullptr, TRUE);
}

void ImageViewerWindow::RotateImage(int quarters) {
    if (files_.empty() || index_ < 0) {
        return;
    }
    rotation_ = (rotation_ + quarters + 4) % 4;
    fitMode_ = true;
    panX_ = panY_ = 0.0;
    RequestDecode();
    ResetSlideshow();
}

void ImageViewerWindow::ToggleFullscreen() {
    if (!window_) {
        return;
    }

    if (!fullscreen_) {
        savedPlacement_.length = sizeof(savedPlacement_);
        GetWindowPlacement(window_, &savedPlacement_);
        savedStyle_ = static_cast<DWORD>(GetWindowLongPtrW(window_, GWL_STYLE));
        savedExStyle_ = static_cast<DWORD>(GetWindowLongPtrW(window_, GWL_EXSTYLE));
        GetWindowRect(window_, &savedRect_);

        SetMenu(window_, nullptr);
        ShowWindow(status_, SW_HIDE);
        SetWindowLongPtrW(window_, GWL_STYLE, WS_POPUP | WS_VISIBLE);
        SetWindowLongPtrW(window_, GWL_EXSTYLE, savedExStyle_);

        HMONITOR monitor = MonitorFromWindow(window_, MONITOR_DEFAULTTONEAREST);
        MONITORINFO info{};
        info.cbSize = sizeof(info);
        if (GetMonitorInfoW(monitor, &info)) {
            SetWindowPos(
                window_, HWND_TOP,
                info.rcMonitor.left, info.rcMonitor.top,
                info.rcMonitor.right - info.rcMonitor.left,
                info.rcMonitor.bottom - info.rcMonitor.top,
                SWP_FRAMECHANGED | SWP_SHOWWINDOW);
        }
        fullscreen_ = true;
        SetFocus(window_);
    } else {
        SetWindowLongPtrW(window_, GWL_STYLE, savedStyle_);
        SetWindowLongPtrW(window_, GWL_EXSTYLE, savedExStyle_);
        SetMenu(window_, menu_);
        ShowWindow(status_, SW_SHOW);
        SetWindowPos(
            window_, nullptr,
            savedRect_.left, savedRect_.top,
            savedRect_.right - savedRect_.left,
            savedRect_.bottom - savedRect_.top,
            SWP_FRAMECHANGED | SWP_NOZORDER | SWP_NOACTIVATE);
        DrawMenuBar(window_);
        fullscreen_ = false;
        Layout();
    }
    UpdateMenuChecks();
    InvalidateRect(window_, nullptr, TRUE);
}

void ImageViewerWindow::ToggleSlideshow() {
    if (slideshow_) {
        StopSlideshow();
    } else {
        StartSlideshow();
    }
}

void ImageViewerWindow::StartSlideshow() {
    if (files_.size() < 2) {
        SetStatus(L"幻灯片至少需要两张图片");
        return;
    }
    slideshow_ = true;
    SetTimer(window_, kSlideshowTimer, 5000, nullptr);
    UpdateMenuChecks();
}

void ImageViewerWindow::StopSlideshow() {
    if (slideshow_) {
        KillTimer(window_, kSlideshowTimer);
        slideshow_ = false;
        UpdateMenuChecks();
    }
}

void ImageViewerWindow::ResetSlideshow() {
    if (slideshow_) {
        KillTimer(window_, kSlideshowTimer);
        SetTimer(window_, kSlideshowTimer, 5000, nullptr);
    }
}

void ImageViewerWindow::OnTimer() {
    if (slideshow_) {
        NextImage(false);
    }
}

void ImageViewerWindow::SetDefaultViewer() {
    if (!wxcore::FileAssociation::RegisterAll(kImageApp)) {
        MessageBoxW(window_, L"注册图片文件关联失败。", L"WxImage", MB_OK | MB_ICONERROR);
        return;
    }
    wxcore::FileAssociation::SetDefaultWhereUnset(kImageApp);
    MessageBoxW(
        window_,
        L"已注册 JPG / PNG / BMP / GIF / TIFF / WebP / ICO 文件关联。\n"
        L"接下来将打开系统设置，请在“默认应用”中选择 WxImage。",
        L"WxImage",
        MB_OK | MB_ICONINFORMATION);
    wxcore::FileAssociation::OpenDefaultAppsSettings();
}

void ImageViewerWindow::ShowAbout() {
    MessageBoxW(
        window_,
        L"WxImage 0.1\n\nC++ / Win32 / WIC\n轻量图片查看器",
        L"关于 WxImage",
        MB_OK | MB_ICONINFORMATION);
}

void ImageViewerWindow::SaveSettings() {
    if (window_ && !fullscreen_) {
        wxcore::SaveWindowPlacement(kSettingsKey, window_);
    }
}

void ImageViewerWindow::HandleCopyData(const std::wstring& path) {
    if (path.empty()) {
        return;
    }
    std::error_code error;
    if (std::filesystem::is_directory(path, error)) {
        OpenFolder(path);
    } else {
        OpenPath(path);
    }
}

void ImageViewerWindow::OnCopyData(const COPYDATASTRUCT* data) {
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

void ImageViewerWindow::OpenFromCommandLine(const std::wstring& commandLine) {
    if (commandLine.empty()) {
        return;
    }
    int argc = 0;
    LPWSTR* argv = CommandLineToArgvW(commandLine.c_str(), &argc);
    if (!argv) {
        return;
    }
    std::wstring path;
    for (int i = 1; i < argc; ++i) {
        if (argv[i] && argv[i][0] != L'-') {
            path = argv[i];
            break;
        }
    }
    LocalFree(argv);
    if (path.empty()) {
        return;
    }

    std::error_code error;
    if (std::filesystem::is_directory(path, error)) {
        OpenFolder(path);
    } else {
        OpenPath(path);
    }
}

LRESULT CALLBACK ImageViewerWindow::WndProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam) {
    ImageViewerWindow* self = reinterpret_cast<ImageViewerWindow*>(GetWindowLongPtrW(window, GWLP_USERDATA));
    if (message == WM_NCCREATE) {
        auto* create = reinterpret_cast<CREATESTRUCTW*>(lParam);
        self = static_cast<ImageViewerWindow*>(create->lpCreateParams);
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

LRESULT ImageViewerWindow::HandleMessage(UINT message, WPARAM wParam, LPARAM lParam) {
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
        switch (LOWORD(wParam)) {
        case IDM_FILE_OPEN: OpenFileDialog(); return 0;
        case IDM_FILE_OPEN_FOLDER: OpenFolderDialog(); return 0;
        case IDM_FILE_SET_DEFAULT: SetDefaultViewer(); return 0;
        case IDM_FILE_EXIT: SendMessageW(window_, WM_CLOSE, 0, 0); return 0;
        case IDM_VIEW_FIT: FitWindow(); return 0;
        case IDM_VIEW_ACTUAL: ActualSize(); return 0;
        case IDM_VIEW_ZOOM_IN: {
            RECT rect{};
            GetClientRect(window_, &rect);
            POINT center{rect.right / 2, rect.bottom / 2};
            ZoomAt(center, 1.25);
            return 0;
        }
        case IDM_VIEW_ZOOM_OUT: {
            RECT rect{};
            GetClientRect(window_, &rect);
            POINT center{rect.right / 2, rect.bottom / 2};
            ZoomAt(center, 0.8);
            return 0;
        }
        case IDM_VIEW_ROTATE_LEFT: RotateImage(-1); return 0;
        case IDM_VIEW_ROTATE_RIGHT: RotateImage(1); return 0;
        case IDM_VIEW_FULLSCREEN: ToggleFullscreen(); return 0;
        case IDM_VIEW_SLIDESHOW: ToggleSlideshow(); return 0;
        case IDM_NAV_PREV: PrevImage(true); return 0;
        case IDM_NAV_NEXT: NextImage(true); return 0;
        case IDM_HELP_ABOUT: ShowAbout(); return 0;
        default: break;
        }
        break;

    case WM_INITMENUPOPUP:
        UpdateMenuChecks();
        return 0;

    case WM_APP_IMAGE_READY:
        OnImageReady(wParam, lParam);
        return 0;

    case WM_TIMER:
        if (wParam == kSlideshowTimer) {
            OnTimer();
        }
        return 0;

    case WM_COPYDATA:
        OnCopyData(reinterpret_cast<const COPYDATASTRUCT*>(lParam));
        return TRUE;

    case WM_DROPFILES: {
        HDROP drop = reinterpret_cast<HDROP>(wParam);
        const UINT length = DragQueryFileW(drop, 0, nullptr, 0);
        if (length > 0) {
            std::wstring path(length + 1, L'\0');
            DragQueryFileW(drop, 0, path.data(), length + 1);
            path.resize(length);
            std::error_code error;
            if (std::filesystem::is_directory(path, error)) {
                OpenFolder(path);
            } else {
                OpenPath(path);
            }
        }
        DragFinish(drop);
        return 0;
    }

    case WM_LBUTTONDOWN:
        if (image_) {
            dragging_ = true;
            dragStart_ = POINT{GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam)};
            dragPanX_ = panX_;
            dragPanY_ = panY_;
            SetCapture(window_);
            SetCursor(LoadCursorW(nullptr, IDC_SIZEALL));
        }
        return 0;

    case WM_MOUSEMOVE:
        if (dragging_) {
            const POINT point{GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam)};
            panX_ = dragPanX_ + (point.x - dragStart_.x);
            panY_ = dragPanY_ + (point.y - dragStart_.y);
            UpdateStatus();
            InvalidateRect(window_, nullptr, FALSE);
        }
        return 0;

    case WM_LBUTTONUP:
        if (dragging_) {
            dragging_ = false;
            ReleaseCapture();
        }
        return 0;

    case WM_LBUTTONDBLCLK:
        if (fitMode_) {
            ActualSize();
        } else {
            FitWindow();
        }
        return 0;

    case WM_MOUSEWHEEL: {
        POINT point{GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam)};
        ScreenToClient(window_, &point);
        const int delta = GET_WHEEL_DELTA_WPARAM(wParam);
        ZoomAt(point, delta > 0 ? 1.1 : 1.0 / 1.1);
        return 0;
    }

    case WM_SETCURSOR:
        if (LOWORD(lParam) == HTCLIENT) {
            if (image_) {
                SetCursor(LoadCursorW(nullptr, IDC_SIZEALL));
            } else {
                SetCursor(LoadCursorW(nullptr, IDC_ARROW));
            }
            return TRUE;
        }
        break;

    case WM_KEYDOWN: {
        const bool ctrl = (GetKeyState(VK_CONTROL) & 0x8000) != 0;
        const bool shift = (GetKeyState(VK_SHIFT) & 0x8000) != 0;
        if (ctrl && shift && wParam == 'O') {
            OpenFolderDialog();
            return 0;
        }
        if (ctrl && wParam == 'O') {
            OpenFileDialog();
            return 0;
        }
        if (ctrl && wParam == '0') {
            FitWindow();
            return 0;
        }
        if (ctrl && wParam == '1') {
            ActualSize();
            return 0;
        }
        if (ctrl && (wParam == VK_ADD || wParam == VK_OEM_PLUS)) {
            RECT rect{};
            GetClientRect(window_, &rect);
            ZoomAt(POINT{rect.right / 2, rect.bottom / 2}, 1.25);
            return 0;
        }
        if (ctrl && (wParam == VK_SUBTRACT || wParam == VK_OEM_MINUS)) {
            RECT rect{};
            GetClientRect(window_, &rect);
            ZoomAt(POINT{rect.right / 2, rect.bottom / 2}, 0.8);
            return 0;
        }
        switch (wParam) {
        case VK_LEFT:
        case VK_PRIOR:
            PrevImage(true);
            return 0;
        case VK_RIGHT:
        case VK_NEXT:
            NextImage(true);
            return 0;
        case VK_F11:
        case VK_RETURN:
            ToggleFullscreen();
            return 0;
        case VK_ESCAPE:
            if (fullscreen_) {
                ToggleFullscreen();
            }
            return 0;
        case VK_SPACE:
            ToggleSlideshow();
            return 0;
        case 'R':
            if (shift) {
                RotateImage(-1);
            } else {
                RotateImage(1);
            }
            return 0;
        default:
            break;
        }
        break;
    }

    case WM_GETMINMAXINFO: {
        auto* info = reinterpret_cast<MINMAXINFO*>(lParam);
        info->ptMinTrackSize.x = Scale(420);
        info->ptMinTrackSize.y = Scale(300);
        return 0;
    }

    case WM_DPICHANGED: {
        const int newDpi = static_cast<int>(HIWORD(wParam));
        const bool changed = newDpi != dpi_;
        dpi_ = newDpi;
        CreateFonts();
        if (status_ && fontUi_) {
            SendMessageW(status_, WM_SETFONT, reinterpret_cast<WPARAM>(fontUi_), TRUE);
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
        DetectTheme();
        InvalidateRect(window_, nullptr, TRUE);
        return 0;

    case WM_CLOSE:
        StopSlideshow();
        SaveSettings();
        if (image_) {
            DeleteObject(image_);
            image_ = nullptr;
        }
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
