#include "NoteWindow.h"

#include <windows.h>
#include <commctrl.h>
#include <commdlg.h>
#include <objbase.h>
#include <richedit.h>
#include <shellapi.h>
#include <shobjidl.h>
#include <windowsx.h>

#include <algorithm>
#include <cstddef>
#include <cstring>
#include <cwchar>
#include <cwctype>
#include <filesystem>
#include <memory>
#include <new>
#include <string>
#include <utility>
#include <vector>

#include "FileText.h"
#include "resource.h"
#include "wxcore/ComPtr.h"
#include "wxcore/FileAssociation.h"
#include "wxcore/Log.h"
#include "wxcore/Messages.h"
#include "wxcore/SingleInstance.h"
#include "wxcore/WindowPlacement.h"
#include "wxui/Dpi.h"
#include "wxui/Theme.h"

namespace {

constexpr wchar_t kWindowClass[] = L"WxNoteMainWindow";
constexpr int kEditorId = 101;
constexpr int kStatusId = 102;
// A 64 MiB LF file expands to roughly 128M characters after CRLF
// normalization, so the editor limit is twice the byte cap.
constexpr int kMaxTextChars = 128 * 1024 * 1024;

const wxcore::AssociationFormat kNoteFormats[] = {
    {L".txt", L"WxNote.txt", L"文本文档", L"text/plain", 2},
    {L".log", L"WxNote.log", L"日志文件", L"text/plain", 3},
    {L".ini", L"WxNote.ini", L"配置文件", L"text/plain", 4},
    {L".md", L"WxNote.md", L"Markdown 文档", L"text/markdown", 5},
};

const wxcore::AssociationApp kNoteApp{
    L"WxNote",
    L"WxNote.exe",
    L"WxNote 记事本",
    L"text",
    kNoteFormats,
    _countof(kNoteFormats)};

void CopyFaceName(wchar_t* destination, size_t capacity, const std::wstring& source) {
    if (!destination || capacity == 0) {
        return;
    }
    const size_t count = std::min(source.size(), capacity - 1);
    if (count > 0) {
        std::wmemcpy(destination, source.data(), count);
    }
    destination[count] = L'\0';
}

std::wstring EscapeMenuText(const std::wstring& text) {
    std::wstring escaped;
    escaped.reserve(text.size());
    for (const wchar_t ch : text) {
        if (ch == L'&') {
            escaped.push_back(L'&');
        }
        escaped.push_back(ch);
    }
    return escaped;
}

UINT EncodingMenuId(wxnote::TextEncoding encoding) {
    switch (encoding) {
    case wxnote::TextEncoding::Ansi:
        return IDM_ENCODING_ANSI;
    case wxnote::TextEncoding::Utf8:
        return IDM_ENCODING_UTF8;
    case wxnote::TextEncoding::Utf8Bom:
        return IDM_ENCODING_UTF8BOM;
    case wxnote::TextEncoding::Utf16LE:
        return IDM_ENCODING_UTF16LE;
    case wxnote::TextEncoding::Utf16BE:
        return IDM_ENCODING_UTF16BE;
    }
    return IDM_ENCODING_UTF8;
}

UINT EolMenuId(wxnote::LineEnding ending) {
    switch (ending) {
    case wxnote::LineEnding::Crlf:
        return IDM_EOL_CRLF;
    case wxnote::LineEnding::Lf:
        return IDM_EOL_LF;
    case wxnote::LineEnding::Cr:
        return IDM_EOL_CR;
    }
    return IDM_EOL_CRLF;
}

std::wstring ShellItemPath(IShellItem* item) {
    if (!item) {
        return {};
    }
    PWSTR raw = nullptr;
    if (FAILED(item->GetDisplayName(SIGDN_FILESYSPATH, &raw)) || !raw) {
        return {};
    }
    std::wstring path(raw);
    CoTaskMemFree(raw);
    return path;
}

std::wstring PickOpenFile(HWND owner) {
    ComPtr<IFileOpenDialog> dialog;
    if (FAILED(CoCreateInstance(
            CLSID_FileOpenDialog,
            nullptr,
            CLSCTX_INPROC_SERVER,
            IID_PPV_ARGS(dialog.GetAddressOf()))) ||
        !dialog) {
        return {};
    }

    DWORD options = 0;
    if (FAILED(dialog->GetOptions(&options))) {
        return {};
    }
    dialog->SetOptions(
        options | FOS_FILEMUSTEXIST | FOS_FORCEFILESYSTEM | FOS_PATHMUSTEXIST);
    dialog->SetTitle(L"打开文本文件");
    COMDLG_FILTERSPEC filters[] = {
        {L"文本文件", L"*.txt;*.log;*.ini;*.md"},
        {L"所有文件", L"*.*"}};
    dialog->SetFileTypes(static_cast<UINT>(_countof(filters)), filters);

    if (FAILED(dialog->Show(owner))) {
        return {};
    }

    ComPtr<IShellItem> item;
    if (FAILED(dialog->GetResult(item.GetAddressOf())) || !item) {
        return {};
    }
    return ShellItemPath(item.Get());
}

std::wstring PickSaveFile(HWND owner, const std::wstring& suggestedName) {
    ComPtr<IFileSaveDialog> dialog;
    if (FAILED(CoCreateInstance(
            CLSID_FileSaveDialog,
            nullptr,
            CLSCTX_INPROC_SERVER,
            IID_PPV_ARGS(dialog.GetAddressOf()))) ||
        !dialog) {
        return {};
    }

    DWORD options = 0;
    if (FAILED(dialog->GetOptions(&options))) {
        return {};
    }
    dialog->SetOptions(options | FOS_OVERWRITEPROMPT | FOS_FORCEFILESYSTEM | FOS_PATHMUSTEXIST);
    dialog->SetTitle(L"另存为");
    dialog->SetDefaultExtension(L"txt");
    if (!suggestedName.empty()) {
        dialog->SetFileName(suggestedName.c_str());
    }
    COMDLG_FILTERSPEC filters[] = {
        {L"文本文件", L"*.txt;*.log;*.ini;*.md"},
        {L"所有文件", L"*.*"}};
    dialog->SetFileTypes(static_cast<UINT>(_countof(filters)), filters);

    if (FAILED(dialog->Show(owner))) {
        return {};
    }

    ComPtr<IShellItem> item;
    if (FAILED(dialog->GetResult(item.GetAddressOf())) || !item) {
        return {};
    }
    return ShellItemPath(item.Get());
}

bool FindRange(
    HWND editor,
    const wxnoteapp::FindOptions& options,
    LONG start,
    LONG end,
    bool forward,
    CHARRANGE* match) {
    if (!editor || !match || options.text.empty()) {
        return false;
    }

    FINDTEXTEXW find{};
    find.chrg.cpMin = start;
    find.chrg.cpMax = end;
    find.lpstrText = options.text.c_str();

    WPARAM flags = 0;
    if (forward) {
        flags |= FR_DOWN;
    }
    if (options.matchCase) {
        flags |= FR_MATCHCASE;
    }
    if (options.wholeWord) {
        flags |= FR_WHOLEWORD;
    }

    const LRESULT found = SendMessageW(
        editor,
        EM_FINDTEXTEXW,
        flags,
        reinterpret_cast<LPARAM>(&find));
    if (found == -1 || find.chrgText.cpMax <= find.chrgText.cpMin) {
        return false;
    }
    *match = find.chrgText;
    return true;
}

} // namespace

NoteWindow::NoteWindow(HINSTANCE instance) : instance_(instance) {
}

NoteWindow::~NoteWindow() {
    if (editor_ && IsWindow(editor_)) {
        RemoveWindowSubclass(editor_, EditorSubclassProc, 1);
    }
    findDialog_.reset();
    DeleteUiFont();
    if (fontEditor_) {
        DeleteObject(fontEditor_);
        fontEditor_ = nullptr;
    }
    if (richEditLib_) {
        FreeLibrary(richEditLib_);
        richEditLib_ = nullptr;
    }
}

const wchar_t* NoteWindow::ClassName() {
    return kWindowClass;
}

int NoteWindow::Dpi() const {
    return wxui::GetDpi(window_);
}

int NoteWindow::Scale(int value) const {
    return wxui::Scale(value, dpi_);
}

bool NoteWindow::Create() {
    dpi_ = Dpi();
    LoadSettings();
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
    if (!RegisterClassExW(&wc) && GetLastError() != ERROR_CLASS_ALREADY_EXISTS) {
        return false;
    }

    menu_ = BuildMenu();

    int width = Scale(900);
    int height = Scale(700);
    int x = CW_USEDEFAULT;
    int y = CW_USEDEFAULT;
    wxcore::WindowPlacementState placement{};
    if (wxcore::LoadWindowPlacement(wxnoteapp::kSettingsKey, &placement) &&
        placement.hasWindowRect) {
        x = placement.windowRect.left;
        y = placement.windowRect.top;
        width = placement.windowRect.right - placement.windowRect.left;
        height = placement.windowRect.bottom - placement.windowRect.top;
    }

    window_ = CreateWindowExW(
        0,
        kWindowClass,
        L"无标题 - WxNote",
        WS_OVERLAPPEDWINDOW,
        x,
        y,
        width,
        height,
        nullptr,
        menu_,
        instance_,
        this);
    if (!window_) {
        return false;
    }

    dpi_ = Dpi();
    CreateUiFont();
    if (!CreateEditor()) {
        return false;
    }
    CreateStatusBar();

    accel_ = LoadAcceleratorsW(instance_, MAKEINTRESOURCEW(IDR_ACCEL));
    findDialog_ = std::make_unique<wxnoteapp::FindReplaceDialog>(instance_, window_, this);
    DragAcceptFiles(window_, TRUE);

    RebuildRecentMenu();
    Layout();
    UpdateTitle();
    UpdateStatus();
    UpdateMenuState();
    return true;
}

void NoteWindow::Show(int command) {
    if (!window_) {
        return;
    }
    ShowWindow(window_, command);
    UpdateWindow(window_);
    if (editor_) {
        SetFocus(editor_);
    }
}

HMENU NoteWindow::BuildMenu() {
    HMENU fileMenu = CreatePopupMenu();
    recentMenu_ = CreatePopupMenu();
    AppendMenuW(fileMenu, MF_STRING, IDM_FILE_NEW, L"新建(&N)\tCtrl+N");
    AppendMenuW(fileMenu, MF_STRING, IDM_FILE_OPEN, L"打开(&O)...\tCtrl+O");
    AppendMenuW(fileMenu, MF_STRING, IDM_FILE_SAVE, L"保存(&S)\tCtrl+S");
    AppendMenuW(fileMenu, MF_STRING, IDM_FILE_SAVE_AS, L"另存为(&A)...\tCtrl+Shift+S");
    AppendMenuW(fileMenu, MF_SEPARATOR, 0, nullptr);
    AppendMenuW(fileMenu, MF_POPUP, reinterpret_cast<UINT_PTR>(recentMenu_), L"最近使用(&R)");
    AppendMenuW(fileMenu, MF_SEPARATOR, 0, nullptr);
    AppendMenuW(fileMenu, MF_STRING, IDM_FILE_SET_DEFAULT, L"设为默认记事本(&D)...");
    AppendMenuW(fileMenu, MF_SEPARATOR, 0, nullptr);
    AppendMenuW(fileMenu, MF_STRING, IDM_FILE_EXIT, L"退出(&X)\tAlt+F4");

    editMenu_ = CreatePopupMenu();
    AppendMenuW(editMenu_, MF_STRING, IDM_EDIT_UNDO, L"撤销(&U)\tCtrl+Z");
    AppendMenuW(editMenu_, MF_STRING, IDM_EDIT_REDO, L"重做(&R)\tCtrl+Y");
    AppendMenuW(editMenu_, MF_SEPARATOR, 0, nullptr);
    AppendMenuW(editMenu_, MF_STRING, IDM_EDIT_CUT, L"剪切(&T)\tCtrl+X");
    AppendMenuW(editMenu_, MF_STRING, IDM_EDIT_COPY, L"复制(&C)\tCtrl+C");
    AppendMenuW(editMenu_, MF_STRING, IDM_EDIT_PASTE, L"粘贴(&P)\tCtrl+V");
    AppendMenuW(editMenu_, MF_STRING, IDM_EDIT_DELETE, L"删除(&L)\tDel");
    AppendMenuW(editMenu_, MF_SEPARATOR, 0, nullptr);
    AppendMenuW(editMenu_, MF_STRING, IDM_EDIT_FIND, L"查找(&F)...\tCtrl+F");
    AppendMenuW(editMenu_, MF_STRING, IDM_EDIT_FIND_NEXT, L"查找下一个(&N)\tF3");
    AppendMenuW(editMenu_, MF_STRING, IDM_EDIT_REPLACE, L"替换(&H)...\tCtrl+H");
    AppendMenuW(editMenu_, MF_STRING, IDM_EDIT_GOTO, L"转到(&G)...\tCtrl+G");
    AppendMenuW(editMenu_, MF_SEPARATOR, 0, nullptr);
    AppendMenuW(editMenu_, MF_STRING, IDM_EDIT_SELECT_ALL, L"全选(&A)\tCtrl+A");
    AppendMenuW(editMenu_, MF_STRING, IDM_EDIT_TIME_DATE, L"时间/日期(&D)\tF5");

    formatMenu_ = CreatePopupMenu();
    encodingMenu_ = CreatePopupMenu();
    AppendMenuW(encodingMenu_, MF_STRING, IDM_ENCODING_ANSI, L"ANSI");
    AppendMenuW(encodingMenu_, MF_STRING, IDM_ENCODING_UTF8, L"UTF-8");
    AppendMenuW(encodingMenu_, MF_STRING, IDM_ENCODING_UTF8BOM, L"UTF-8 BOM");
    AppendMenuW(encodingMenu_, MF_STRING, IDM_ENCODING_UTF16LE, L"UTF-16 LE");
    AppendMenuW(encodingMenu_, MF_STRING, IDM_ENCODING_UTF16BE, L"UTF-16 BE");
    eolMenu_ = CreatePopupMenu();
    AppendMenuW(eolMenu_, MF_STRING, IDM_EOL_CRLF, L"Windows (CRLF)");
    AppendMenuW(eolMenu_, MF_STRING, IDM_EOL_LF, L"Unix (LF)");
    AppendMenuW(eolMenu_, MF_STRING, IDM_EOL_CR, L"Mac (CR)");
    AppendMenuW(formatMenu_, MF_STRING, IDM_FORMAT_WRAP, L"自动换行(&W)");
    AppendMenuW(formatMenu_, MF_STRING, IDM_FORMAT_FONT, L"字体(&F)...");
    AppendMenuW(formatMenu_, MF_SEPARATOR, 0, nullptr);
    AppendMenuW(formatMenu_, MF_POPUP, reinterpret_cast<UINT_PTR>(encodingMenu_), L"编码(&E)");
    AppendMenuW(formatMenu_, MF_POPUP, reinterpret_cast<UINT_PTR>(eolMenu_), L"换行符(&L)");

    viewMenu_ = CreatePopupMenu();
    AppendMenuW(viewMenu_, MF_STRING, IDM_VIEW_ZOOM_IN, L"放大(&I)\tCtrl++");
    AppendMenuW(viewMenu_, MF_STRING, IDM_VIEW_ZOOM_OUT, L"缩小(&O)\tCtrl+-");
    AppendMenuW(viewMenu_, MF_STRING, IDM_VIEW_ZOOM_RESET, L"恢复默认缩放(&R)\tCtrl+0");
    AppendMenuW(viewMenu_, MF_SEPARATOR, 0, nullptr);
    AppendMenuW(viewMenu_, MF_STRING, IDM_VIEW_STATUSBAR, L"状态栏(&S)");

    HMENU helpMenu = CreatePopupMenu();
    AppendMenuW(helpMenu, MF_STRING, IDM_HELP_ABOUT, L"关于(&A)...");

    HMENU menu = CreateMenu();
    AppendMenuW(menu, MF_POPUP, reinterpret_cast<UINT_PTR>(fileMenu), L"文件(&F)");
    AppendMenuW(menu, MF_POPUP, reinterpret_cast<UINT_PTR>(editMenu_), L"编辑(&E)");
    AppendMenuW(menu, MF_POPUP, reinterpret_cast<UINT_PTR>(formatMenu_), L"格式(&O)");
    AppendMenuW(menu, MF_POPUP, reinterpret_cast<UINT_PTR>(viewMenu_), L"查看(&V)");
    AppendMenuW(menu, MF_POPUP, reinterpret_cast<UINT_PTR>(helpMenu), L"帮助(&H)");
    return menu;
}

bool NoteWindow::CreateEditor() {
    richEditLib_ = LoadLibraryW(L"Msftedit.dll");
    if (!richEditLib_) {
        MessageBoxW(
            window_,
            L"无法加载 Msftedit.dll，RichEdit 编辑器不可用。",
            L"WxNote",
            MB_OK | MB_ICONERROR);
        return false;
    }

    const DWORD style =
        WS_CHILD | WS_VISIBLE | WS_TABSTOP | WS_VSCROLL | WS_HSCROLL |
        ES_MULTILINE | ES_AUTOVSCROLL | ES_WANTRETURN | ES_NOHIDESEL | ES_NOOLEDRAGDROP;
    editor_ = CreateWindowExW(
        0,
        MSFTEDIT_CLASS,
        L"",
        style,
        0,
        0,
        0,
        0,
        window_,
        reinterpret_cast<HMENU>(kEditorId),
        instance_,
        nullptr);
    if (!editor_) {
        MessageBoxW(window_, L"编辑器创建失败。", L"WxNote", MB_OK | MB_ICONERROR);
        return false;
    }

    // Rich mode is used so font/color formatting applies in dark themes. The
    // editor still behaves as plain text: WM_PASTE and Ctrl+V are intercepted,
    // Ctrl+B/I/U are ignored, and saving always reads plain text via EM_GETTEXTEX.
    SendMessageW(
        editor_,
        EM_SETTEXTMODE,
        0,
        TM_RICHTEXT | TM_MULTILEVELUNDO | TM_MULTICODEPAGE);
    SendMessageW(editor_, EM_SETUNDOLIMIT, 0, 1000);
    SendMessageW(editor_, EM_EXLIMITTEXT, 0, kMaxTextChars);
    SendMessageW(editor_, EM_SETEVENTMASK, 0, ENM_CHANGE | ENM_SELCHANGE);
    SendMessageW(editor_, EM_HIDESELECTION, FALSE, 0);
    SetWindowSubclass(editor_, EditorSubclassProc, 1, reinterpret_cast<DWORD_PTR>(this));
    DragAcceptFiles(editor_, TRUE);

    ApplyWordWrap();
    ApplyEditorFormat();
    ApplyZoom(settings_.zoomPercent);
    return true;
}

bool NoteWindow::CreateStatusBar() {
    status_ = CreateWindowExW(
        0,
        STATUSCLASSNAMEW,
        nullptr,
        WS_CHILD | WS_VISIBLE | SBARS_SIZEGRIP,
        0,
        0,
        0,
        0,
        window_,
        reinterpret_cast<HMENU>(kStatusId),
        instance_,
        nullptr);
    if (!status_) {
        return false;
    }
    if (fontUi_) {
        SendMessageW(status_, WM_SETFONT, reinterpret_cast<WPARAM>(fontUi_), TRUE);
    }
    ShowWindow(status_, settings_.statusBar ? SW_SHOW : SW_HIDE);
    return true;
}

void NoteWindow::CreateUiFont() {
    DeleteUiFont();
    fontUi_ = CreateFontW(
        -MulDiv(9, dpi_, 72),
        0,
        0,
        0,
        FW_NORMAL,
        FALSE,
        FALSE,
        FALSE,
        DEFAULT_CHARSET,
        OUT_DEFAULT_PRECIS,
        CLIP_DEFAULT_PRECIS,
        CLEARTYPE_QUALITY,
        DEFAULT_PITCH,
        L"Segoe UI");
}

void NoteWindow::DeleteUiFont() {
    if (fontUi_) {
        DeleteObject(fontUi_);
        fontUi_ = nullptr;
    }
}

void NoteWindow::DetectTheme() {
    theme_ = wxui::DetectTheme();
}

void NoteWindow::Layout() {
    if (!window_) {
        return;
    }

    if (status_) {
        ShowWindow(status_, settings_.statusBar ? SW_SHOW : SW_HIDE);
        SendMessageW(status_, WM_SIZE, 0, 0);
    }

    RECT client{};
    GetClientRect(window_, &client);
    int statusHeight = 0;
    if (status_ && settings_.statusBar) {
        RECT statusRect{};
        GetWindowRect(status_, &statusRect);
        statusHeight = statusRect.bottom - statusRect.top;
    }

    if (editor_) {
        MoveWindow(
            editor_,
            0,
            0,
            static_cast<int>(client.right),
            static_cast<int>(std::max<LONG>(0, client.bottom - statusHeight)),
            TRUE);
    }
    UpdateStatusParts();
}

void NoteWindow::UpdateStatusParts() {
    if (!status_ || !settings_.statusBar) {
        return;
    }
    RECT client{};
    GetClientRect(window_, &client);
    int widths[4] = {
        static_cast<int>(client.right) - Scale(330),
        static_cast<int>(client.right) - Scale(240),
        static_cast<int>(client.right) - Scale(120),
        -1};
    if (widths[0] < Scale(80)) {
        widths[0] = Scale(80);
    }
    if (widths[1] <= widths[0]) {
        widths[1] = widths[0] + Scale(40);
    }
    if (widths[2] <= widths[1]) {
        widths[2] = widths[1] + Scale(40);
    }
    SendMessageW(status_, SB_SETPARTS, 4, reinterpret_cast<LPARAM>(widths));
}

void NoteWindow::SetStatusPart(int part, const std::wstring& text) {
    if (!status_ || !settings_.statusBar) {
        return;
    }
    std::wstring value = text;
    SendMessageW(status_, SB_SETTEXTW, static_cast<WPARAM>(part), reinterpret_cast<LPARAM>(value.c_str()));
}

void NoteWindow::SetStatusMessage(const std::wstring& text) {
    SetStatusPart(0, text);
}

void NoteWindow::UpdateStatus() {
    if (!editor_ || !status_ || !settings_.statusBar) {
        return;
    }

    CHARRANGE selection{};
    SendMessageW(editor_, EM_EXGETSEL, 0, reinterpret_cast<LPARAM>(&selection));

    LONG line = static_cast<LONG>(SendMessageW(editor_, EM_EXLINEFROMCHAR, 0, selection.cpMin));
    if (line < 0) {
        line = 0;
    }
    LONG lineStart = static_cast<LONG>(SendMessageW(editor_, EM_LINEINDEX, static_cast<WPARAM>(line), 0));
    if (lineStart < 0) {
        lineStart = 0;
    }
    const LONG column = selection.cpMin - lineStart + 1;

    std::wstring position;
    if (selection.cpMax > selection.cpMin) {
        position = L"已选择 " + std::to_wstring(selection.cpMax - selection.cpMin) + L" 个字符";
    } else {
        position = L"第 " + std::to_wstring(line + 1) + L" 行，第 " +
                   std::to_wstring(column) + L" 列";
    }
    if (readOnly_) {
        position += L" · 只读";
    }

    SetStatusPart(0, position);
    SetStatusPart(1, wxnote::EncodingName(encoding_));
    SetStatusPart(2, wxnote::LineEndingName(lineEnding_));
    SetStatusPart(3, std::to_wstring(settings_.zoomPercent) + L"%");
}

void NoteWindow::UpdateTitle() {
    if (!window_) {
        return;
    }
    std::wstring name = path_.empty() ? L"无标题" : wxnoteapp::FileName(path_);
    if (readOnly_) {
        name += L"（只读）";
    }
    const std::wstring title = (modified_ ? L"*" : L"") + name + L" - WxNote";
    SetWindowTextW(window_, title.c_str());
}

void NoteWindow::UpdateMenuState() {
    if (!menu_ || !editor_) {
        return;
    }

    const bool canUndo = SendMessageW(editor_, EM_CANUNDO, 0, 0) != 0;
    const bool canRedo = SendMessageW(editor_, EM_CANREDO, 0, 0) != 0;

    CHARRANGE selection{};
    SendMessageW(editor_, EM_EXGETSEL, 0, reinterpret_cast<LPARAM>(&selection));
    const bool hasSelection = selection.cpMax > selection.cpMin;

    const bool canPaste =
        IsClipboardFormatAvailable(CF_UNICODETEXT) != FALSE ||
        IsClipboardFormatAvailable(CF_TEXT) != FALSE;

    EnableMenuItem(editMenu_, IDM_EDIT_UNDO, MF_BYCOMMAND | (canUndo ? MF_ENABLED : MF_GRAYED));
    EnableMenuItem(editMenu_, IDM_EDIT_REDO, MF_BYCOMMAND | (canRedo ? MF_ENABLED : MF_GRAYED));
    EnableMenuItem(editMenu_, IDM_EDIT_CUT, MF_BYCOMMAND | (hasSelection ? MF_ENABLED : MF_GRAYED));
    EnableMenuItem(editMenu_, IDM_EDIT_COPY, MF_BYCOMMAND | (hasSelection ? MF_ENABLED : MF_GRAYED));
    EnableMenuItem(editMenu_, IDM_EDIT_PASTE, MF_BYCOMMAND | (canPaste ? MF_ENABLED : MF_GRAYED));
    EnableMenuItem(editMenu_, IDM_EDIT_DELETE, MF_BYCOMMAND | (hasSelection ? MF_ENABLED : MF_GRAYED));
    EnableMenuItem(
        editMenu_,
        IDM_EDIT_FIND_NEXT,
        MF_BYCOMMAND | (lastFind_.text.empty() ? MF_GRAYED : MF_ENABLED));

    CheckMenuItem(
        formatMenu_,
        IDM_FORMAT_WRAP,
        MF_BYCOMMAND | (settings_.wordWrap ? MF_CHECKED : MF_UNCHECKED));
    CheckMenuItem(
        viewMenu_,
        IDM_VIEW_STATUSBAR,
        MF_BYCOMMAND | (settings_.statusBar ? MF_CHECKED : MF_UNCHECKED));
    CheckMenuRadioItem(
        encodingMenu_,
        IDM_ENCODING_ANSI,
        IDM_ENCODING_UTF16BE,
        EncodingMenuId(encoding_),
        MF_BYCOMMAND);
    CheckMenuRadioItem(
        eolMenu_,
        IDM_EOL_CRLF,
        IDM_EOL_CR,
        EolMenuId(lineEnding_),
        MF_BYCOMMAND);
}

void NoteWindow::ApplyEditorFormat() {
    if (!editor_) {
        return;
    }

    const int weight = settings_.fontWeight > 0 ? settings_.fontWeight : FW_NORMAL;
    LOGFONTW logFont{};
    logFont.lfHeight = -MulDiv(settings_.fontPointTenths, dpi_, 720);
    logFont.lfWeight = weight;
    logFont.lfItalic = settings_.fontItalic ? TRUE : FALSE;
    logFont.lfCharSet = settings_.fontCharset;
    logFont.lfPitchAndFamily = FIXED_PITCH | FF_MODERN;
    logFont.lfQuality = CLEARTYPE_QUALITY;
    CopyFaceName(logFont.lfFaceName, LF_FACESIZE, settings_.fontFace);

    CHARFORMAT2W format{};
    format.cbSize = sizeof(format);
    format.dwMask =
        CFM_FACE | CFM_SIZE | CFM_WEIGHT | CFM_ITALIC | CFM_CHARSET | CFM_COLOR;
    format.dwEffects = settings_.fontItalic ? CFE_ITALIC : 0;
    format.yHeight = static_cast<LONG>(settings_.fontPointTenths) * 2;
    format.wWeight = static_cast<WORD>(std::clamp(weight, 0, 1000));
    format.bCharSet = settings_.fontCharset;
    format.crTextColor = theme_.text;
    CopyFaceName(format.szFaceName, LF_FACESIZE, settings_.fontFace);

    const bool wasModified = modified_;
    suppressNotifications_ = true;

    HFONT newFont = CreateFontIndirectW(&logFont);
    if (newFont) {
        SendMessageW(editor_, WM_SETFONT, reinterpret_cast<WPARAM>(newFont), TRUE);
        if (fontEditor_) {
            DeleteObject(fontEditor_);
        }
        fontEditor_ = newFont;
    }

    SendMessageW(editor_, EM_SETCHARFORMAT, SCF_ALL, reinterpret_cast<LPARAM>(&format));
    SendMessageW(editor_, EM_SETCHARFORMAT, SCF_DEFAULT, reinterpret_cast<LPARAM>(&format));
    SendMessageW(editor_, EM_SETBKGNDCOLOR, 0, theme_.background);
    SendMessageW(editor_, EM_SETMODIFY, wasModified ? TRUE : FALSE, 0);

    suppressNotifications_ = false;
    modified_ = wasModified;
    if (!wasModified) {
        SendMessageW(editor_, EM_EMPTYUNDOBUFFER, 0, 0);
    }
}

void NoteWindow::ApplyEditorColors() {
    if (!editor_) {
        return;
    }

    CHARFORMAT2W format{};
    format.cbSize = sizeof(format);
    format.dwMask = CFM_COLOR;
    format.crTextColor = theme_.text;

    const bool wasModified = modified_;
    suppressNotifications_ = true;
    SendMessageW(editor_, EM_SETBKGNDCOLOR, 0, theme_.background);
    SendMessageW(editor_, EM_SETCHARFORMAT, SCF_ALL, reinterpret_cast<LPARAM>(&format));
    SendMessageW(editor_, EM_SETMODIFY, wasModified ? TRUE : FALSE, 0);
    suppressNotifications_ = false;
    modified_ = wasModified;
    if (!wasModified) {
        SendMessageW(editor_, EM_EMPTYUNDOBUFFER, 0, 0);
    }
}

void NoteWindow::ApplyWordWrap() {
    if (!editor_) {
        return;
    }
    SendMessageW(editor_, EM_SETTARGETDEVICE, 0, settings_.wordWrap ? 0 : 1);
    SendMessageW(
        editor_,
        EM_SHOWSCROLLBAR,
        SB_HORZ,
        settings_.wordWrap ? FALSE : TRUE);
}

bool NoteWindow::ApplyZoom(int percent) {
    if (!editor_) {
        return false;
    }
    settings_.zoomPercent = std::clamp(percent, 10, 500);
    SendMessageW(
        editor_,
        EM_SETZOOM,
        static_cast<WPARAM>(settings_.zoomPercent),
        100);
    UpdateStatus();
    return true;
}

void NoteWindow::ZoomBy(int delta) {
    ApplyZoom(settings_.zoomPercent + delta);
}

void NoteWindow::SetEditorText(const std::wstring& text) {
    if (!editor_) {
        return;
    }
    suppressNotifications_ = true;
    SendMessageW(editor_, WM_SETTEXT, 0, reinterpret_cast<LPARAM>(text.c_str()));
    SendMessageW(editor_, EM_SETMODIFY, FALSE, 0);
    SendMessageW(editor_, EM_EMPTYUNDOBUFFER, 0, 0);
    CHARRANGE selection{0, 0};
    SendMessageW(editor_, EM_EXSETSEL, 0, reinterpret_cast<LPARAM>(&selection));
    suppressNotifications_ = false;
    modified_ = false;
    ApplyEditorFormat();
}

std::wstring NoteWindow::EditorText() const {
    if (!editor_) {
        return {};
    }

    GETTEXTLENGTHEX lengthRequest{};
    lengthRequest.flags = GTL_USECRLF | GTL_NUMCHARS;
    lengthRequest.codepage = 1200;
    LONG length = static_cast<LONG>(
        SendMessageW(editor_, EM_GETTEXTLENGTHEX, reinterpret_cast<WPARAM>(&lengthRequest), 0));
    if (length < 0) {
        length = 0;
    }

    std::wstring text(static_cast<size_t>(length) * 2 + 2, L'\0');
    GETTEXTEX request{};
    request.cb = static_cast<DWORD>(text.size() * sizeof(wchar_t));
    request.flags = GT_USECRLF;
    request.codepage = 1200;
    SendMessageW(editor_, EM_GETTEXTEX, reinterpret_cast<WPARAM>(&request), reinterpret_cast<LPARAM>(text.data()));
    text.resize(wcsnlen(text.c_str(), text.size()));
    return text;
}

void NoteWindow::SetModified(bool modified) {
    modified_ = modified;
    if (editor_) {
        SendMessageW(editor_, EM_SETMODIFY, modified ? TRUE : FALSE, 0);
    }
    UpdateTitle();
}

LONG NoteWindow::TextLength() const {
    if (!editor_) {
        return 0;
    }
    GETTEXTLENGTHEX request{};
    request.flags = GTL_DEFAULT | GTL_NUMCHARS;
    request.codepage = 1200;
    const LONG length = static_cast<LONG>(
        SendMessageW(editor_, EM_GETTEXTLENGTHEX, reinterpret_cast<WPARAM>(&request), 0));
    return length < 0 ? 0 : length;
}

LONG NoteWindow::CurrentLineIndex() const {
    if (!editor_) {
        return 0;
    }
    CHARRANGE selection{};
    SendMessageW(editor_, EM_EXGETSEL, 0, reinterpret_cast<LPARAM>(&selection));
    const LONG line = static_cast<LONG>(
        SendMessageW(editor_, EM_EXLINEFROMCHAR, 0, selection.cpMin));
    return line < 0 ? 0 : line;
}

wchar_t NoteWindow::CharAt(LONG position) const {
    if (!editor_ || position < 0 || position >= TextLength()) {
        return L'\0';
    }
    wchar_t buffer[2] = {};
    TEXTRANGEW range{};
    range.chrg.cpMin = position;
    range.chrg.cpMax = position + 1;
    range.lpstrText = buffer;
    SendMessageW(editor_, EM_GETTEXTRANGE, 0, reinterpret_cast<LPARAM>(&range));
    return buffer[0];
}

std::wstring NoteWindow::SelectedText() const {
    if (!editor_) {
        return {};
    }
    CHARRANGE selection{};
    SendMessageW(editor_, EM_EXGETSEL, 0, reinterpret_cast<LPARAM>(&selection));
    const LONG length = selection.cpMax - selection.cpMin;
    if (length <= 0) {
        return {};
    }

    std::wstring text(static_cast<size_t>(length) + 1, L'\0');
    TEXTRANGEW range{};
    range.chrg = selection;
    range.lpstrText = text.data();
    SendMessageW(editor_, EM_GETTEXTRANGE, 0, reinterpret_cast<LPARAM>(&range));
    text.resize(wcsnlen(text.c_str(), text.size()));
    return text;
}

bool NoteWindow::SelectMatch(const CHARRANGE& range) {
    if (!editor_) {
        return false;
    }
    SendMessageW(editor_, EM_EXSETSEL, 0, reinterpret_cast<LPARAM>(&range));
    SendMessageW(editor_, EM_SCROLLCARET, 0, 0);
    UpdateStatus();
    return true;
}

std::wstring NoteWindow::SelectedTextForFind() {
    const std::wstring text = SelectedText();
    if (text.empty() || text.size() > 256u) {
        return {};
    }
    if (text.find_first_of(L"\r\n") != std::wstring::npos) {
        return {};
    }
    return text;
}

bool NoteWindow::FindNext(const wxnoteapp::FindOptions& options) {
    lastFind_ = options;
    if (!editor_ || options.text.empty()) {
        ShowFindDialog(false);
        return false;
    }

    CHARRANGE selection{};
    SendMessageW(editor_, EM_EXGETSEL, 0, reinterpret_cast<LPARAM>(&selection));
    CHARRANGE match{};

    if (!options.reverse) {
        if (FindRange(editor_, options, selection.cpMax, -1, true, &match)) {
            return SelectMatch(match);
        }
        if (options.wrap &&
            FindRange(editor_, options, 0, selection.cpMax, true, &match)) {
            return SelectMatch(match);
        }
    } else {
        if (selection.cpMin > 0 &&
            FindRange(editor_, options, 0, selection.cpMin, false, &match)) {
            return SelectMatch(match);
        }
        const LONG length = TextLength();
        if (options.wrap && selection.cpMin < length &&
            FindRange(editor_, options, selection.cpMin, length, false, &match)) {
            return SelectMatch(match);
        }
    }

    MessageBeep(MB_ICONASTERISK);
    MessageBoxW(
        window_,
        (L"找不到“" + options.text + L"”。").c_str(),
        L"WxNote",
        MB_OK | MB_ICONINFORMATION);
    return false;
}

bool NoteWindow::ReplaceCurrent(const wxnoteapp::FindOptions& options) {
    lastFind_ = options;
    if (!editor_ || options.text.empty()) {
        return false;
    }
    if (!SelectionMatches(options)) {
        return FindNext(options);
    }

    SendMessageW(
        editor_,
        EM_REPLACESEL,
        TRUE,
        reinterpret_cast<LPARAM>(options.replacement.c_str()));
    SetModified(true);
    UpdateStatus();
    FindNext(options);
    return true;
}

int NoteWindow::ReplaceAll(const wxnoteapp::FindOptions& options) {
    lastFind_ = options;
    if (!editor_ || options.text.empty()) {
        return 0;
    }

    const bool wasModified = modified_;
    suppressNotifications_ = true;
    SendMessageW(editor_, WM_SETREDRAW, FALSE, 0);

    LONG cursor = 0;
    int count = 0;
    LONG textLength = TextLength();
    while (cursor <= textLength) {
        CHARRANGE match{};
        if (!FindRange(editor_, options, cursor, -1, true, &match)) {
            break;
        }
        SendMessageW(editor_, EM_EXSETSEL, 0, reinterpret_cast<LPARAM>(&match));
        SendMessageW(
            editor_,
            EM_REPLACESEL,
            TRUE,
            reinterpret_cast<LPARAM>(options.replacement.c_str()));

        CHARRANGE after{};
        SendMessageW(editor_, EM_EXGETSEL, 0, reinterpret_cast<LPARAM>(&after));
        cursor = after.cpMax;
        ++count;
        textLength = TextLength();
        if (cursor > textLength) {
            break;
        }
    }

    SendMessageW(editor_, WM_SETREDRAW, TRUE, 0);
    InvalidateRect(editor_, nullptr, TRUE);
    suppressNotifications_ = false;

    if (count > 0) {
        SetModified(true);
    } else {
        modified_ = wasModified;
    }
    UpdateStatus();
    if (count == 0) {
        MessageBeep(MB_ICONASTERISK);
    }
    SetStatusMessage(
        count > 0 ? (L"已替换 " + std::to_wstring(count) + L" 处") : L"未找到匹配内容");
    return count;
}

bool NoteWindow::SelectionMatches(const wxnoteapp::FindOptions& options) {
    if (!editor_) {
        return false;
    }
    CHARRANGE selection{};
    SendMessageW(editor_, EM_EXGETSEL, 0, reinterpret_cast<LPARAM>(&selection));
    if (selection.cpMax <= selection.cpMin) {
        return false;
    }

    const std::wstring selected = SelectedText();
    if (selected.empty()) {
        return false;
    }

    const bool equal = options.matchCase
        ? selected == options.text
        : CompareStringOrdinal(
              selected.c_str(),
              static_cast<int>(selected.size()),
              options.text.c_str(),
              static_cast<int>(options.text.size()),
              TRUE) == CSTR_EQUAL;
    if (!equal) {
        return false;
    }
    if (!options.wholeWord) {
        return true;
    }

    auto isWord = [](wchar_t ch) {
        return std::iswalnum(static_cast<wint_t>(ch)) != 0 || ch == L'_';
    };
    if (selection.cpMin > 0 && isWord(CharAt(selection.cpMin - 1))) {
        return false;
    }
    if (selection.cpMax < TextLength() && isWord(CharAt(selection.cpMax))) {
        return false;
    }
    return true;
}

void NoteWindow::GoToLine(int line) {
    if (!editor_) {
        return;
    }
    int count = LineCount();
    line = std::clamp(line, 1, count);
    const LONG index = static_cast<LONG>(
        SendMessageW(editor_, EM_LINEINDEX, static_cast<WPARAM>(line - 1), 0));
    CHARRANGE selection{index, index};
    SendMessageW(editor_, EM_EXSETSEL, 0, reinterpret_cast<LPARAM>(&selection));
    SendMessageW(editor_, EM_SCROLLCARET, 0, 0);
    SetFocus(editor_);
    UpdateStatus();
}

int NoteWindow::LineCount() const {
    if (!editor_) {
        return 1;
    }
    const LRESULT count = SendMessageW(editor_, EM_GETLINECOUNT, 0, 0);
    return count > 0 ? static_cast<int>(count) : 1;
}

int NoteWindow::CurrentLine() const {
    return static_cast<int>(CurrentLineIndex()) + 1;
}

void NoteWindow::ShowFindDialog(bool replaceMode) {
    if (!window_) {
        return;
    }
    if (!findDialog_) {
        findDialog_ = std::make_unique<wxnoteapp::FindReplaceDialog>(instance_, window_, this);
    }
    findDialog_->Show(replaceMode);
}

void NoteWindow::OnFindNextCommand() {
    wxnoteapp::FindOptions options = lastFind_;
    if (findDialog_ && findDialog_->ReadCurrentOptions(&options)) {
        lastFind_ = options;
    }
    if (options.text.empty()) {
        ShowFindDialog(false);
        return;
    }
    FindNext(options);
}

void NoteWindow::InsertDateTime() {
    if (!editor_) {
        return;
    }
    SYSTEMTIME now{};
    GetLocalTime(&now);
    wchar_t timeText[64] = {};
    wchar_t dateText[64] = {};
    GetTimeFormatW(
        LOCALE_USER_DEFAULT,
        TIME_NOSECONDS,
        &now,
        nullptr,
        timeText,
        static_cast<int>(_countof(timeText)));
    GetDateFormatW(
        LOCALE_USER_DEFAULT,
        DATE_SHORTDATE,
        &now,
        nullptr,
        dateText,
        static_cast<int>(_countof(dateText)));
    std::wstring text = std::wstring(timeText) + L" " + dateText;
    SendMessageW(editor_, EM_REPLACESEL, TRUE, reinterpret_cast<LPARAM>(text.c_str()));
    UpdateStatus();
}

void NoteWindow::ChooseFontDialog() {
    if (!window_) {
        return;
    }

    LOGFONTW logFont{};
    logFont.lfHeight = -MulDiv(settings_.fontPointTenths, dpi_, 720);
    logFont.lfWeight = settings_.fontWeight;
    logFont.lfItalic = settings_.fontItalic ? TRUE : FALSE;
    logFont.lfCharSet = settings_.fontCharset;
    logFont.lfPitchAndFamily = FIXED_PITCH | FF_MODERN;
    CopyFaceName(logFont.lfFaceName, LF_FACESIZE, settings_.fontFace);

    CHOOSEFONTW choose{};
    choose.lStructSize = sizeof(choose);
    choose.hwndOwner = window_;
    choose.lpLogFont = &logFont;
    choose.iPointSize = settings_.fontPointTenths;
    choose.Flags = CF_SCREENFONTS | CF_INITTOLOGFONTSTRUCT | CF_NOVERTFONTS;
    if (!ChooseFontW(&choose)) {
        return;
    }

    settings_.fontFace = logFont.lfFaceName;
    settings_.fontPointTenths = choose.iPointSize > 0
        ? choose.iPointSize
        : MulDiv(-logFont.lfHeight, 720, dpi_);
    settings_.fontPointTenths = std::clamp(settings_.fontPointTenths, 40, 720);
    settings_.fontWeight = logFont.lfWeight;
    settings_.fontItalic = logFont.lfItalic != 0;
    settings_.fontCharset = logFont.lfCharSet;
    ApplyEditorFormat();
    UpdateStatus();
}

void NoteWindow::SetEncoding(wxnote::TextEncoding encoding) {
    if (encoding_ == encoding) {
        return;
    }
    encoding_ = encoding;
    SetModified(true);
    UpdateStatus();
    UpdateMenuState();
}

void NoteWindow::SetLineEnding(wxnote::LineEnding ending) {
    if (lineEnding_ == ending) {
        return;
    }
    lineEnding_ = ending;
    SetModified(true);
    UpdateStatus();
    UpdateMenuState();
}

void NoteWindow::NewDocument() {
    if (!PromptSaveChanges()) {
        return;
    }
    path_.clear();
    encoding_ = wxnote::TextEncoding::Utf8;
    lineEnding_ = wxnote::LineEnding::Crlf;
    readOnly_ = false;
    SetEditorText(L"");
    UpdateTitle();
    UpdateStatus();
    UpdateMenuState();
    SetFocus(editor_);
}

bool NoteWindow::OpenFileDialog() {
    const std::wstring path = PickOpenFile(window_);
    if (path.empty()) {
        return false;
    }
    return OpenPath(path);
}

bool NoteWindow::OpenPath(const std::wstring& path) {
    if (path.empty()) {
        return false;
    }

    const DWORD attributes = GetFileAttributesW(path.c_str());
    if (attributes == INVALID_FILE_ATTRIBUTES) {
        MessageBoxW(window_, L"文件不存在或无法访问。", L"WxNote", MB_OK | MB_ICONERROR);
        return false;
    }
    if ((attributes & FILE_ATTRIBUTE_DIRECTORY) != 0) {
        MessageBoxW(window_, L"请选择一个文件，而不是文件夹。", L"WxNote", MB_OK | MB_ICONINFORMATION);
        return false;
    }
    return LoadFile(path);
}

bool NoteWindow::LoadFile(const std::wstring& path) {
    wxnoteapp::LoadedFile file;
    if (!wxnoteapp::ReadFileBytes(path, &file)) {
        MessageBoxW(window_, file.error.c_str(), L"WxNote", MB_OK | MB_ICONERROR);
        LogError(L"打开文件失败：" + path + L" " + file.error);
        return false;
    }

    wxnote::DecodedText decoded;
    if (!wxnote::DecodeText(file.bytes, &decoded)) {
        MessageBoxW(window_, L"无法解码该文件。", L"WxNote", MB_OK | MB_ICONERROR);
        return false;
    }

    if (!PromptSaveChanges()) {
        return false;
    }

    path_ = wxnoteapp::FullPath(path);
    encoding_ = decoded.encoding;
    lineEnding_ = decoded.lineEnding;
    readOnly_ = file.readOnly;
    SetEditorText(decoded.text);
    AddRecentFile(path_);
    UpdateTitle();
    UpdateStatus();
    UpdateMenuState();
    SetFocus(editor_);
    return true;
}

bool NoteWindow::SaveDocument() {
    if (path_.empty()) {
        return SaveAs();
    }

    const DWORD attributes = GetFileAttributesW(path_.c_str());
    if (attributes != INVALID_FILE_ATTRIBUTES &&
        (attributes & FILE_ATTRIBUTE_READONLY) != 0) {
        MessageBoxW(
            window_,
            L"文件为只读，将另存为。",
            L"WxNote",
            MB_OK | MB_ICONINFORMATION);
        return SaveAs();
    }
    return WriteToPath(path_);
}

bool NoteWindow::SaveAs() {
    const std::wstring suggested = path_.empty()
        ? L"新建文本文档.txt"
        : wxnoteapp::FileName(path_);
    const std::wstring path = PickSaveFile(window_, suggested);
    if (path.empty()) {
        return false;
    }

    const std::wstring oldPath = path_;
    path_ = wxnoteapp::FullPath(path);
    if (!WriteToPath(path_)) {
        path_ = oldPath;
        UpdateTitle();
        return false;
    }
    readOnly_ = false;
    UpdateTitle();
    UpdateStatus();
    return true;
}

bool NoteWindow::WriteToPath(const std::wstring& path) {
    if (path.empty()) {
        return false;
    }

    std::wstring text;
    try {
        text = EditorText();
    } catch (const std::bad_alloc&) {
        MessageBoxW(
            window_,
            L"内存不足，无法读取编辑区内容。",
            L"WxNote",
            MB_OK | MB_ICONERROR);
        return false;
    }

    if (encoding_ == wxnote::TextEncoding::Ansi &&
        !wxnote::CanEncode(text, wxnote::TextEncoding::Ansi)) {
        const int answer = MessageBoxW(
            window_,
            L"当前文档包含 ANSI 编码无法表示的字符。\n是否改用 UTF-8 编码保存？",
            L"WxNote",
            MB_YESNO | MB_ICONQUESTION);
        if (answer != IDYES) {
            return false;
        }
        encoding_ = wxnote::TextEncoding::Utf8;
    }

    std::vector<uint8_t> bytes;
    if (!wxnote::EncodeText(text, encoding_, lineEnding_, &bytes)) {
        MessageBoxW(
            window_,
            L"无法按当前编码保存文本。请改用 UTF-8 或 UTF-16。",
            L"WxNote",
            MB_OK | MB_ICONERROR);
        return false;
    }

    std::wstring error;
    if (!wxnoteapp::WriteFileBytes(path, bytes, &error)) {
        MessageBoxW(
            window_,
            (L"保存失败：\n" + path + L"\n" + error).c_str(),
            L"WxNote",
            MB_OK | MB_ICONERROR);
        LogError(L"保存文件失败：" + path + L" " + error);
        return false;
    }

    path_ = path;
    readOnly_ = false;
    SetModified(false);
    AddRecentFile(path_);
    UpdateStatus();
    return true;
}

bool NoteWindow::PromptSaveChanges() {
    if (!modified_) {
        return true;
    }

    const std::wstring name = path_.empty() ? L"无标题" : wxnoteapp::FileName(path_);
    const int answer = MessageBoxW(
        window_,
        (L"是否保存对“" + name + L"”的更改？").c_str(),
        L"WxNote",
        MB_YESNOCANCEL | MB_ICONWARNING);
    if (answer == IDCANCEL) {
        return false;
    }
    if (answer == IDNO) {
        return true;
    }
    return SaveDocument();
}

void NoteWindow::AddRecentFile(const std::wstring& path) {
    const std::wstring full = wxnoteapp::FullPath(path);
    if (full.empty()) {
        return;
    }

    auto same = [&full](const std::wstring& value) {
        return CompareStringOrdinal(
                   value.c_str(),
                   -1,
                   full.c_str(),
                   -1,
                   TRUE) == CSTR_EQUAL;
    };
    auto found = std::find_if(
        settings_.recentFiles.begin(),
        settings_.recentFiles.end(),
        same);
    if (found != settings_.recentFiles.end()) {
        settings_.recentFiles.erase(found);
    }
    settings_.recentFiles.insert(settings_.recentFiles.begin(), full);
    if (settings_.recentFiles.size() > wxnoteapp::kRecentFileLimit) {
        settings_.recentFiles.resize(wxnoteapp::kRecentFileLimit);
    }
    RebuildRecentMenu();
}

void NoteWindow::RebuildRecentMenu() {
    if (!recentMenu_) {
        return;
    }
    while (GetMenuItemCount(recentMenu_) > 0) {
        DeleteMenu(recentMenu_, 0, MF_BYPOSITION);
    }

    if (settings_.recentFiles.empty()) {
        AppendMenuW(recentMenu_, MF_STRING | MF_GRAYED, 0, L"（无）");
        return;
    }

    const size_t count = std::min<size_t>(
        settings_.recentFiles.size(),
        wxnoteapp::kRecentFileLimit);
    for (size_t i = 0; i < count; ++i) {
        const std::wstring label = EscapeMenuText(settings_.recentFiles[i]);
        AppendMenuW(
            recentMenu_,
            MF_STRING,
            IDM_RECENT_FIRST + static_cast<UINT>(i),
            label.c_str());
    }
}

void NoteWindow::OpenRecent(size_t index) {
    if (index >= settings_.recentFiles.size()) {
        return;
    }
    const std::wstring path = settings_.recentFiles[index];
    if (GetFileAttributesW(path.c_str()) == INVALID_FILE_ATTRIBUTES) {
        const int answer = MessageBoxW(
            window_,
            L"该文件不存在，是否从最近使用中移除？",
            L"WxNote",
            MB_YESNO | MB_ICONQUESTION);
        if (answer == IDYES) {
            settings_.recentFiles.erase(settings_.recentFiles.begin() + static_cast<std::ptrdiff_t>(index));
            RebuildRecentMenu();
        }
        return;
    }
    OpenPath(path);
}

void NoteWindow::SetDefaultNote() {
    if (!wxcore::FileAssociation::RegisterAll(kNoteApp)) {
        MessageBoxW(window_, L"注册文件关联失败。", L"WxNote", MB_OK | MB_ICONERROR);
        return;
    }
    wxcore::FileAssociation::SetDefaultWhereUnset(kNoteApp);
    MessageBoxW(
        window_,
        L"已注册 .txt / .log / .ini / .md 文件关联候选。\n"
        L"接下来将打开系统“默认应用”设置，请在列表中选择 WxNote。",
        L"WxNote",
        MB_OK | MB_ICONINFORMATION);
    wxcore::FileAssociation::OpenDefaultAppsSettings();
}

void NoteWindow::ShowAbout() {
    MessageBoxW(
        window_,
        L"WxNote 0.1\n\nC++ / Win32 / RichEdit\n轻量记事本，可替代系统记事本",
        L"关于 WxNote",
        MB_OK | MB_ICONINFORMATION);
}

void NoteWindow::OnCommand(UINT id) {
    if (id >= IDM_RECENT_FIRST && id <= IDM_RECENT_LAST) {
        OpenRecent(static_cast<size_t>(id - IDM_RECENT_FIRST));
        return;
    }

    switch (id) {
    case IDM_FILE_NEW:
        NewDocument();
        break;
    case IDM_FILE_OPEN:
        OpenFileDialog();
        break;
    case IDM_FILE_SAVE:
        SaveDocument();
        break;
    case IDM_FILE_SAVE_AS:
        SaveAs();
        break;
    case IDM_FILE_SET_DEFAULT:
        SetDefaultNote();
        break;
    case IDM_FILE_EXIT:
        SendMessageW(window_, WM_CLOSE, 0, 0);
        return;

    case IDM_EDIT_UNDO:
        if (editor_) {
            SendMessageW(editor_, EM_UNDO, 0, 0);
            UpdateStatus();
        }
        break;
    case IDM_EDIT_REDO:
        if (editor_) {
            SendMessageW(editor_, EM_REDO, 0, 0);
            UpdateStatus();
        }
        break;
    case IDM_EDIT_CUT:
        if (editor_) {
            SendMessageW(editor_, WM_CUT, 0, 0);
        }
        break;
    case IDM_EDIT_COPY:
        if (editor_) {
            SendMessageW(editor_, WM_COPY, 0, 0);
        }
        break;
    case IDM_EDIT_PASTE:
        if (editor_) {
            SendMessageW(editor_, WM_PASTE, 0, 0);
        }
        break;
    case IDM_EDIT_DELETE:
        if (editor_) {
            SendMessageW(editor_, EM_REPLACESEL, TRUE, reinterpret_cast<LPARAM>(L""));
        }
        break;
    case IDM_EDIT_FIND:
        ShowFindDialog(false);
        break;
    case IDM_EDIT_FIND_NEXT:
        OnFindNextCommand();
        break;
    case IDM_EDIT_REPLACE:
        ShowFindDialog(true);
        break;
    case IDM_EDIT_GOTO:
        wxnoteapp::GoToDialog::Show(instance_, window_, this);
        break;
    case IDM_EDIT_SELECT_ALL:
        if (editor_) {
            SendMessageW(editor_, EM_SETSEL, 0, -1);
            SetFocus(editor_);
            UpdateStatus();
        }
        break;
    case IDM_EDIT_TIME_DATE:
        InsertDateTime();
        break;

    case IDM_FORMAT_WRAP:
        settings_.wordWrap = !settings_.wordWrap;
        ApplyWordWrap();
        UpdateMenuState();
        break;
    case IDM_FORMAT_FONT:
        ChooseFontDialog();
        break;
    case IDM_ENCODING_ANSI:
        SetEncoding(wxnote::TextEncoding::Ansi);
        break;
    case IDM_ENCODING_UTF8:
        SetEncoding(wxnote::TextEncoding::Utf8);
        break;
    case IDM_ENCODING_UTF8BOM:
        SetEncoding(wxnote::TextEncoding::Utf8Bom);
        break;
    case IDM_ENCODING_UTF16LE:
        SetEncoding(wxnote::TextEncoding::Utf16LE);
        break;
    case IDM_ENCODING_UTF16BE:
        SetEncoding(wxnote::TextEncoding::Utf16BE);
        break;
    case IDM_EOL_CRLF:
        SetLineEnding(wxnote::LineEnding::Crlf);
        break;
    case IDM_EOL_LF:
        SetLineEnding(wxnote::LineEnding::Lf);
        break;
    case IDM_EOL_CR:
        SetLineEnding(wxnote::LineEnding::Cr);
        break;

    case IDM_VIEW_ZOOM_IN:
        ZoomBy(10);
        break;
    case IDM_VIEW_ZOOM_OUT:
        ZoomBy(-10);
        break;
    case IDM_VIEW_ZOOM_RESET:
        ApplyZoom(100);
        break;
    case IDM_VIEW_STATUSBAR:
        settings_.statusBar = !settings_.statusBar;
        Layout();
        UpdateStatus();
        UpdateMenuState();
        break;

    case IDM_HELP_ABOUT:
        ShowAbout();
        break;

    default:
        break;
    }

    UpdateMenuState();
}

void NoteWindow::OnEditorChange() {
    if (suppressNotifications_ || !editor_) {
        return;
    }
    const bool wasModified = modified_;
    modified_ = SendMessageW(editor_, EM_GETMODIFY, 0, 0) != 0;
    if (modified_ != wasModified) {
        UpdateTitle();
    }
    UpdateStatus();
}

void NoteWindow::OnEditorPaste() {
    if (!editor_) {
        return;
    }

    std::wstring text;
    if (!OpenClipboard(editor_)) {
        return;
    }

    if (HANDLE handle = GetClipboardData(CF_UNICODETEXT)) {
        const auto* value = static_cast<const wchar_t*>(GlobalLock(handle));
        if (value) {
            text = value;
        }
        GlobalUnlock(handle);
    } else if (HANDLE handle = GetClipboardData(CF_TEXT)) {
        const auto* value = static_cast<const char*>(GlobalLock(handle));
        if (value) {
            const int length = static_cast<int>(std::strlen(value));
            if (length > 0) {
                const int wideLength = MultiByteToWideChar(
                    CP_ACP,
                    0,
                    value,
                    length,
                    nullptr,
                    0);
                if (wideLength > 0) {
                    text.resize(static_cast<size_t>(wideLength));
                    MultiByteToWideChar(
                        CP_ACP,
                        0,
                        value,
                        length,
                        text.data(),
                        wideLength);
                }
            }
        }
        GlobalUnlock(handle);
    }
    CloseClipboard();

    if (text.empty()) {
        return;
    }
    text = wxnote::SanitizeText(wxnote::NormalizeToCrlf(text));
    SendMessageW(editor_, EM_REPLACESEL, TRUE, reinterpret_cast<LPARAM>(text.c_str()));
}

void NoteWindow::OnDropFiles(HDROP drop) {
    if (!drop) {
        return;
    }
    const UINT count = DragQueryFileW(drop, 0xFFFFFFFF, nullptr, 0);
    if (count == 0) {
        DragFinish(drop);
        return;
    }

    const UINT length = DragQueryFileW(drop, 0, nullptr, 0);
    std::wstring path(static_cast<size_t>(length) + 1, L'\0');
    DragQueryFileW(drop, 0, path.data(), length + 1);
    path.resize(length);
    DragFinish(drop);

    if (!path.empty()) {
        OpenPath(path);
    }
}

void NoteWindow::OnCopyData(const COPYDATASTRUCT* data) {
    if (!data || data->dwData != kCopyDataMagic || !data->lpData ||
        data->cbData < sizeof(wchar_t)) {
        return;
    }
    const auto* text = static_cast<const wchar_t*>(data->lpData);
    const size_t maxChars = data->cbData / sizeof(wchar_t);
    const size_t length = wcsnlen(text, maxChars);
    if (length > 0) {
        OpenPath(std::wstring(text, length));
    }
}

void NoteWindow::OnThemeChanged() {
    DetectTheme();
    ApplyEditorColors();
    InvalidateRect(window_, nullptr, TRUE);
}

void NoteWindow::LoadSettings() {
    wxnoteapp::LoadEditorSettings(&settings_);
}

void NoteWindow::SaveSettings() {
    if (!window_) {
        return;
    }
    wxcore::SaveWindowPlacement(wxnoteapp::kSettingsKey, window_);
    wxnoteapp::SaveEditorSettings(settings_);
}

void NoteWindow::OpenFromCommandLine(const std::wstring& commandLine) {
    if (commandLine.empty()) {
        return;
    }
    const std::wstring path = wxcore::SingleInstance::FirstCommandLinePath(commandLine.c_str());
    if (!path.empty()) {
        OpenPath(path);
    }
}

void NoteWindow::HandleCopyData(const std::wstring& path) {
    if (!path.empty()) {
        OpenPath(path);
    }
}

bool NoteWindow::PreTranslateMessage(MSG* message) {
    if (!message) {
        return false;
    }
    if (findDialog_ && findDialog_->OwnsMessage(message->hwnd)) {
        return findDialog_->PreTranslate(message);
    }
    if (accel_ && TranslateAcceleratorW(window_, accel_, message)) {
        return true;
    }
    return false;
}

LRESULT CALLBACK NoteWindow::WndProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam) {
    NoteWindow* self = reinterpret_cast<NoteWindow*>(
        GetWindowLongPtrW(window, GWLP_USERDATA));
    if (message == WM_NCCREATE) {
        auto* create = reinterpret_cast<CREATESTRUCTW*>(lParam);
        self = static_cast<NoteWindow*>(create->lpCreateParams);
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

LRESULT CALLBACK NoteWindow::EditorSubclassProc(
    HWND window,
    UINT message,
    WPARAM wParam,
    LPARAM lParam,
    UINT_PTR subclassId,
    DWORD_PTR refData) {
    (void)subclassId;
    auto* self = reinterpret_cast<NoteWindow*>(refData);
    if (!self) {
        return DefSubclassProc(window, message, wParam, lParam);
    }

    switch (message) {
    case WM_PASTE:
        self->OnEditorPaste();
        return 0;
    case WM_DROPFILES:
        self->OnDropFiles(reinterpret_cast<HDROP>(wParam));
        return 0;
    case WM_KEYDOWN:
        if ((GetKeyState(VK_CONTROL) & 0x8000) != 0) {
            if (wParam == 'V') {
                self->OnEditorPaste();
                return 0;
            }
            // RichEdit in rich mode would apply character formatting for these.
            if (wParam == 'B' || wParam == 'I' || wParam == 'U') {
                return 0;
            }
        }
        if ((GetKeyState(VK_SHIFT) & 0x8000) != 0 && wParam == VK_INSERT) {
            self->OnEditorPaste();
            return 0;
        }
        break;
    case WM_CHAR:
        // TranslateMessage still creates control characters for Ctrl+letter.
        // They must not be inserted as text after the shortcuts are handled.
        if ((GetKeyState(VK_CONTROL) & 0x8000) != 0 && wParam < 32) {
            return 0;
        }
        break;
    case WM_CONTEXTMENU: {
        POINT point{GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam)};
        if (point.x == -1 && point.y == -1) {
            RECT rect{};
            GetWindowRect(window, &rect);
            point.x = rect.left + 10;
            point.y = rect.top + 10;
        }
        HMENU menu = CreatePopupMenu();
        AppendMenuW(menu, MF_STRING, IDM_EDIT_UNDO, L"撤销");
        AppendMenuW(menu, MF_STRING, IDM_EDIT_REDO, L"重做");
        AppendMenuW(menu, MF_SEPARATOR, 0, nullptr);
        AppendMenuW(menu, MF_STRING, IDM_EDIT_CUT, L"剪切");
        AppendMenuW(menu, MF_STRING, IDM_EDIT_COPY, L"复制");
        AppendMenuW(menu, MF_STRING, IDM_EDIT_PASTE, L"粘贴");
        AppendMenuW(menu, MF_STRING, IDM_EDIT_DELETE, L"删除");
        AppendMenuW(menu, MF_SEPARATOR, 0, nullptr);
        AppendMenuW(menu, MF_STRING, IDM_EDIT_SELECT_ALL, L"全选");
        TrackPopupMenu(
            menu,
            TPM_RIGHTBUTTON,
            point.x,
            point.y,
            0,
            self->window_,
            nullptr);
        DestroyMenu(menu);
        return 0;
    }
    case WM_MOUSEWHEEL:
        if ((GetKeyState(VK_CONTROL) & 0x8000) != 0) {
            self->ZoomBy(GET_WHEEL_DELTA_WPARAM(wParam) > 0 ? 10 : -10);
            return 0;
        }
        break;
    default:
        break;
    }
    return DefSubclassProc(window, message, wParam, lParam);
}

LRESULT NoteWindow::HandleMessage(UINT message, WPARAM wParam, LPARAM lParam) {
    switch (message) {
    case WM_SIZE:
        Layout();
        return 0;

    case WM_ERASEBKGND: {
        HDC dc = reinterpret_cast<HDC>(wParam);
        RECT client{};
        GetClientRect(window_, &client);
        HBRUSH brush = CreateSolidBrush(theme_.background);
        FillRect(dc, &client, brush);
        DeleteObject(brush);
        return 1;
    }

    case WM_SETFOCUS:
        if (editor_) {
            SetFocus(editor_);
        }
        return 0;

    case WM_COMMAND: {
        const UINT notification = HIWORD(wParam);
        HWND source = reinterpret_cast<HWND>(lParam);
        if (source == editor_ && notification == EN_CHANGE) {
            OnEditorChange();
            return 0;
        }
        if (source == editor_ &&
            (notification == EN_MAXTEXT || notification == EN_ERRSPACE)) {
            MessageBoxW(
                window_,
                L"文本已达到编辑器大小限制。",
                L"WxNote",
                MB_OK | MB_ICONWARNING);
            return 0;
        }
        OnCommand(static_cast<UINT>(LOWORD(wParam)));
        return 0;
    }

    case WM_NOTIFY: {
        auto* header = reinterpret_cast<NMHDR*>(lParam);
        if (header && header->hwndFrom == editor_ && header->code == EN_SELCHANGE) {
            UpdateStatus();
            return 0;
        }
        break;
    }

    case WM_INITMENUPOPUP:
        UpdateMenuState();
        return 0;

    case WM_DROPFILES:
        OnDropFiles(reinterpret_cast<HDROP>(wParam));
        return 0;

    case WM_COPYDATA:
        OnCopyData(reinterpret_cast<const COPYDATASTRUCT*>(lParam));
        return TRUE;

    case WM_MOUSEWHEEL:
        if ((GetKeyState(VK_CONTROL) & 0x8000) != 0) {
            ZoomBy(GET_WHEEL_DELTA_WPARAM(wParam) > 0 ? 10 : -10);
            return 0;
        }
        break;

    case WM_GETMINMAXINFO: {
        auto* info = reinterpret_cast<MINMAXINFO*>(lParam);
        info->ptMinTrackSize.x = Scale(480);
        info->ptMinTrackSize.y = Scale(320);
        return 0;
    }

    case WM_DPICHANGED: {
        const int newDpi = static_cast<int>(HIWORD(wParam));
        if (newDpi != dpi_) {
            dpi_ = newDpi;
            CreateUiFont();
            if (status_) {
                SendMessageW(status_, WM_SETFONT, reinterpret_cast<WPARAM>(fontUi_), TRUE);
            }
        }
        const RECT* suggested = reinterpret_cast<const RECT*>(lParam);
        if (suggested) {
            SetWindowPos(
                window_,
                nullptr,
                suggested->left,
                suggested->top,
                suggested->right - suggested->left,
                suggested->bottom - suggested->top,
                SWP_NOZORDER | SWP_NOACTIVATE);
        }
        ApplyEditorFormat();
        Layout();
        UpdateStatus();
        InvalidateRect(window_, nullptr, TRUE);
        return 0;
    }

    case WM_SETTINGCHANGE:
    case WM_THEMECHANGED:
    case WM_SYSCOLORCHANGE:
        OnThemeChanged();
        return 0;

    case WM_CLOSE:
        if (!PromptSaveChanges()) {
            return 0;
        }
        SaveSettings();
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
