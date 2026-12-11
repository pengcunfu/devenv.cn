#include "PlaylistWindow.h"

#include <commctrl.h>
#include <shellapi.h>

#include <string>

#include "resource.h"
#include "wxcore/Log.h"

namespace {

constexpr wchar_t kClassName[] = L"WxMusicPlaylistWindow";

std::wstring FormatDuration(long long ms) {
    if (ms <= 0) {
        return L"00:00";
    }
    const long long totalSeconds = ms / 1000;
    const long long hours = totalSeconds / 3600;
    const long long minutes = (totalSeconds % 3600) / 60;
    const long long seconds = totalSeconds % 60;
    wchar_t buffer[32] = {};
    if (hours > 0) {
        swprintf(buffer, 32, L"%lld:%02lld:%02lld", hours, minutes, seconds);
    } else {
        swprintf(buffer, 32, L"%02lld:%02lld", minutes, seconds);
    }
    return buffer;
}

} // namespace

PlaylistWindow::PlaylistWindow(PlaylistModel& playlist) : playlist_(playlist) {
}

PlaylistWindow::~PlaylistWindow() {
    if (font_) {
        DeleteObject(font_);
    }
}

void PlaylistWindow::SetCallbacks(IndexCallback play, IndexCallback remove, VoidCallback add, VoidCallback clear) {
    playCallback_ = std::move(play);
    removeCallback_ = std::move(remove);
    addCallback_ = std::move(add);
    clearCallback_ = std::move(clear);
}

bool PlaylistWindow::Create(HINSTANCE instance, HWND owner) {
    if (window_) {
        return true;
    }

    WNDCLASSEXW wc{};
    wc.cbSize = sizeof(wc);
    wc.style = CS_HREDRAW | CS_VREDRAW;
    wc.lpfnWndProc = WndProc;
    wc.hInstance = instance;
    wc.hCursor = LoadCursorW(nullptr, IDC_ARROW);
    wc.hIcon = LoadIconW(instance, MAKEINTRESOURCEW(IDI_APP));
    wc.hIconSm = wc.hIcon;
    wc.hbrBackground = reinterpret_cast<HBRUSH>(COLOR_WINDOW + 1);
    wc.lpszClassName = kClassName;
    RegisterClassExW(&wc);

    window_ = CreateWindowExW(
        0,
        kClassName,
        L"播放列表",
        WS_OVERLAPPEDWINDOW,
        CW_USEDEFAULT, CW_USEDEFAULT, 460, 400,
        owner, nullptr, instance, this);
    LogLine(L"PlaylistWindow::Create hwnd=" + std::to_wstring(reinterpret_cast<ULONG_PTR>(window_)));
    if (!window_) {
        return false;
    }

    UINT dpi = GetDpiForWindow(window_);
    if (dpi == 0) {
        dpi = 96;
    }
    const int fontHeight = -MulDiv(9, static_cast<int>(dpi), 72);
    font_ = CreateFontW(
        fontHeight, 0, 0, 0, FW_NORMAL, FALSE, FALSE, FALSE,
        DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS,
        CLEARTYPE_QUALITY, DEFAULT_PITCH, L"Segoe UI");

    list_ = CreateWindowExW(
        WS_EX_CLIENTEDGE,
        WC_LISTVIEWW,
        L"",
        WS_CHILD | WS_VISIBLE | LVS_REPORT | LVS_SINGLESEL | LVS_SHOWSELALWAYS,
        0, 0, 0, 0,
        window_, reinterpret_cast<HMENU>(IDC_PLAYLIST_LIST), instance, nullptr);

    ListView_SetExtendedListViewStyle(
        list_,
        LVS_EX_FULLROWSELECT | LVS_EX_DOUBLEBUFFER | LVS_EX_HEADERDRAGDROP);

    LVCOLUMNW column{};
    column.mask = LVCF_TEXT | LVCF_WIDTH | LVCF_SUBITEM;
    column.pszText = const_cast<wchar_t*>(L"标题");
    column.cx = 240;
    column.iSubItem = 0;
    ListView_InsertColumn(list_, 0, &column);
    column.pszText = const_cast<wchar_t*>(L"歌手");
    column.cx = 110;
    column.iSubItem = 1;
    ListView_InsertColumn(list_, 1, &column);
    column.pszText = const_cast<wchar_t*>(L"时长");
    column.cx = 64;
    column.iSubItem = 2;
    ListView_InsertColumn(list_, 2, &column);

    addButton_ = CreateWindowExW(
        0, L"BUTTON", L"添加文件…",
        WS_CHILD | WS_VISIBLE | BS_PUSHBUTTON,
        0, 0, 0, 0, window_, reinterpret_cast<HMENU>(IDC_PLAYLIST_ADD), instance, nullptr);
    clearButton_ = CreateWindowExW(
        0, L"BUTTON", L"清空列表",
        WS_CHILD | WS_VISIBLE | BS_PUSHBUTTON,
        0, 0, 0, 0, window_, reinterpret_cast<HMENU>(IDC_PLAYLIST_CLEAR), instance, nullptr);

    if (font_) {
        SendMessageW(list_, WM_SETFONT, reinterpret_cast<WPARAM>(font_), TRUE);
        SendMessageW(addButton_, WM_SETFONT, reinterpret_cast<WPARAM>(font_), TRUE);
        SendMessageW(clearButton_, WM_SETFONT, reinterpret_cast<WPARAM>(font_), TRUE);
    }

    Layout();
    Refresh();
    return true;
}

void PlaylistWindow::Show() {
    if (!window_) {
        return;
    }
    LogLine(L"PlaylistWindow::Show before visible=" + std::to_wstring(IsWindowVisible(window_) != FALSE));
    ShowWindow(window_, SW_SHOWNORMAL);
    SetForegroundWindow(window_);
    Refresh();
    LogLine(L"PlaylistWindow::Show after visible=" + std::to_wstring(IsWindowVisible(window_) != FALSE));
}

void PlaylistWindow::Destroy() {
    if (window_) {
        DestroyWindow(window_);
        window_ = nullptr;
        list_ = nullptr;
        addButton_ = nullptr;
        clearButton_ = nullptr;
    }
}

void PlaylistWindow::Refresh() {
    if (!list_) {
        return;
    }

    SendMessageW(list_, WM_SETREDRAW, FALSE, 0);
    ListView_DeleteAllItems(list_);

    const int current = playlist_.CurrentIndex();
    for (size_t i = 0; i < playlist_.Size(); ++i) {
        const Track& track = playlist_.At(i);
        const std::wstring title = TrackDisplayTitle(track);

        LVITEMW item{};
        item.mask = LVIF_TEXT | LVIF_PARAM;
        item.iItem = static_cast<int>(i);
        item.pszText = const_cast<wchar_t*>(title.c_str());
        item.lParam = static_cast<LPARAM>(i);
        const int row = ListView_InsertItem(list_, &item);
        ListView_SetItemText(list_, row, 1, const_cast<wchar_t*>(track.artist.c_str()));
        const std::wstring duration = FormatDuration(track.durationMs);
        ListView_SetItemText(list_, row, 2, const_cast<wchar_t*>(duration.c_str()));

        if (static_cast<int>(i) == current) {
            ListView_SetItemState(list_, row, LVIS_SELECTED | LVIS_FOCUSED, LVIS_SELECTED | LVIS_FOCUSED);
        }
    }

    SendMessageW(list_, WM_SETREDRAW, TRUE, 0);
    InvalidateRect(list_, nullptr, TRUE);
    if (current >= 0 && current < static_cast<int>(playlist_.Size())) {
        ListView_EnsureVisible(list_, current, FALSE);
    }
}

int PlaylistWindow::SelectedIndex() const {
    if (!list_) {
        return -1;
    }
    const int row = ListView_GetNextItem(list_, -1, LVNI_SELECTED);
    if (row < 0) {
        return -1;
    }
    LVITEMW item{};
    item.mask = LVIF_PARAM;
    item.iItem = row;
    if (!ListView_GetItem(list_, &item)) {
        return -1;
    }
    return static_cast<int>(item.lParam);
}

void PlaylistWindow::OnListDoubleClick() {
    const int index = SelectedIndex();
    if (index >= 0 && playCallback_) {
        playCallback_(index);
    }
}

void PlaylistWindow::RemoveSelected() {
    const int index = SelectedIndex();
    if (index >= 0 && removeCallback_) {
        removeCallback_(index);
        Refresh();
    }
}

void PlaylistWindow::RevealSelected() {
    const int index = SelectedIndex();
    if (index < 0 || index >= static_cast<int>(playlist_.Size())) {
        return;
    }
    const Track& track = playlist_.At(static_cast<size_t>(index));
    if (track.isUrl || track.source.empty()) {
        return;
    }
    const std::wstring command = L"/select,\"" + track.source + L"\"";
    ShellExecuteW(nullptr, L"open", L"explorer.exe", command.c_str(), nullptr, SW_SHOWNORMAL);
}

void PlaylistWindow::OnContextMenu(POINT screenPoint) {
    HMENU menu = CreatePopupMenu();
    AppendMenuW(menu, MF_STRING, IDM_PLAYLIST_PLAY, L"播放");
    AppendMenuW(menu, MF_STRING, IDM_PLAYLIST_REMOVE, L"从列表移除");
    AppendMenuW(menu, MF_SEPARATOR, 0, nullptr);
    AppendMenuW(menu, MF_STRING, IDM_PLAYLIST_REVEAL, L"在资源管理器中显示");

    const int command = TrackPopupMenu(
        menu, TPM_RETURNCMD | TPM_RIGHTBUTTON,
        screenPoint.x, screenPoint.y, 0, window_, nullptr);
    DestroyMenu(menu);

    switch (command) {
    case IDM_PLAYLIST_PLAY: {
        const int index = SelectedIndex();
        if (index >= 0 && playCallback_) {
            playCallback_(index);
        }
        break;
    }
    case IDM_PLAYLIST_REMOVE:
        RemoveSelected();
        break;
    case IDM_PLAYLIST_REVEAL:
        RevealSelected();
        break;
    default:
        break;
    }
}

void PlaylistWindow::Layout() {
    if (!window_) {
        return;
    }
    RECT client{};
    GetClientRect(window_, &client);
    const int margin = 10;
    const int buttonHeight = 28;
    const int buttonWidth = 96;
    const int listHeight = client.bottom - margin * 2 - buttonHeight - 8;

    MoveWindow(list_, margin, margin, client.right - margin * 2, listHeight, TRUE);
    MoveWindow(
        addButton_,
        client.right - margin - buttonWidth * 2 - 8,
        client.bottom - margin - buttonHeight,
        buttonWidth, buttonHeight, TRUE);
    MoveWindow(
        clearButton_,
        client.right - margin - buttonWidth,
        client.bottom - margin - buttonHeight,
        buttonWidth, buttonHeight, TRUE);
}

LRESULT CALLBACK PlaylistWindow::WndProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam) {
    PlaylistWindow* self = reinterpret_cast<PlaylistWindow*>(GetWindowLongPtrW(window, GWLP_USERDATA));
    if (message == WM_NCCREATE) {
        auto* create = reinterpret_cast<CREATESTRUCTW*>(lParam);
        self = static_cast<PlaylistWindow*>(create->lpCreateParams);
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

LRESULT PlaylistWindow::HandleMessage(UINT message, WPARAM wParam, LPARAM lParam) {
    switch (message) {
    case WM_SIZE:
        Layout();
        return 0;

    case WM_COMMAND:
        switch (LOWORD(wParam)) {
        case IDC_PLAYLIST_ADD:
            if (addCallback_) {
                addCallback_();
                Refresh();
            }
            return 0;
        case IDC_PLAYLIST_CLEAR:
            if (MessageBoxW(window_, L"确定清空当前播放列表吗？", L"WxMusic",
                            MB_YESNO | MB_ICONQUESTION) == IDYES) {
                if (clearCallback_) {
                    clearCallback_();
                    Refresh();
                }
            }
            return 0;
        default:
            break;
        }
        break;

    case WM_NOTIFY: {
        auto* header = reinterpret_cast<NMHDR*>(lParam);
        if (header && header->hwndFrom == list_) {
            if (header->code == NM_DBLCLK) {
                OnListDoubleClick();
                return 0;
            }
            if (header->code == NM_RCLICK) {
                POINT point{};
                GetCursorPos(&point);
                OnContextMenu(point);
                return 0;
            }
            if (header->code == LVN_KEYDOWN) {
                auto* key = reinterpret_cast<NMLVKEYDOWN*>(lParam);
                if (key->wVKey == VK_DELETE) {
                    RemoveSelected();
                    return 0;
                }
            }
        }
        break;
    }

    case WM_GETMINMAXINFO: {
        auto* info = reinterpret_cast<MINMAXINFO*>(lParam);
        info->ptMinTrackSize.x = 340;
        info->ptMinTrackSize.y = 260;
        return 0;
    }

    case WM_CLOSE:
        LogLine(L"PlaylistWindow WM_CLOSE");
        ShowWindow(window_, SW_HIDE);
        return 0;

    case WM_NCDESTROY:
        LogLine(L"PlaylistWindow WM_NCDESTROY");
        SetWindowLongPtrW(window_, GWLP_USERDATA, 0);
        return DefWindowProcW(window_, message, wParam, lParam);

    default:
        break;
    }
    return DefWindowProcW(window_, message, wParam, lParam);
}
