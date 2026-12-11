#include "NoteDialogs.h"

#include <windows.h>

#include "resource.h"

namespace {

std::wstring ControlText(HWND dialog, int id) {
    HWND control = GetDlgItem(dialog, id);
    if (!control) {
        return {};
    }
    const int length = GetWindowTextLengthW(control);
    if (length <= 0) {
        return {};
    }
    std::wstring text(static_cast<size_t>(length) + 1, L'\0');
    GetWindowTextW(control, text.data(), length + 1);
    text.resize(static_cast<size_t>(length));
    return text;
}

bool EmptySearch(HWND dialog) {
    if (!ControlText(dialog, IDC_FIND_TEXT).empty()) {
        return false;
    }
    MessageBeep(MB_ICONWARNING);
    SetFocus(GetDlgItem(dialog, IDC_FIND_TEXT));
    return true;
}

} // namespace

namespace wxnoteapp {

FindReplaceDialog::FindReplaceDialog(HINSTANCE instance, HWND owner, NoteDialogHost* host)
    : instance_(instance), owner_(owner), host_(host) {
}

FindReplaceDialog::~FindReplaceDialog() {
    DestroyDialog();
}

bool FindReplaceDialog::Visible() const {
    return hwnd_ && IsWindow(hwnd_) && IsWindowVisible(hwnd_) != FALSE;
}

void FindReplaceDialog::Show(bool replaceMode) {
    if (hwnd_ && replaceMode_ == replaceMode) {
        ShowWindow(hwnd_, SW_SHOWNORMAL);
        SetForegroundWindow(hwnd_);
        SetFocus(GetDlgItem(hwnd_, IDC_FIND_TEXT));
        SendDlgItemMessageW(hwnd_, IDC_FIND_TEXT, EM_SETSEL, 0, -1);
        return;
    }

    DestroyDialog();
    replaceMode_ = replaceMode;

    const std::wstring selected = host_ ? host_->SelectedTextForFind() : std::wstring();
    if (!selected.empty()) {
        options_.text = selected;
    }

    hwnd_ = CreateDialogParamW(
        instance_,
        MAKEINTRESOURCEW(replaceMode_ ? IDD_REPLACE : IDD_FIND),
        owner_,
        DialogProc,
        reinterpret_cast<LPARAM>(this));
    if (!hwnd_) {
        return;
    }

    InitializeControls(hwnd_);
    ShowWindow(hwnd_, SW_SHOWNORMAL);
    SetForegroundWindow(hwnd_);
    SetFocus(GetDlgItem(hwnd_, IDC_FIND_TEXT));
    SendDlgItemMessageW(hwnd_, IDC_FIND_TEXT, EM_SETSEL, 0, -1);
}

void FindReplaceDialog::Hide() {
    if (hwnd_ && IsWindow(hwnd_)) {
        ShowWindow(hwnd_, SW_HIDE);
    }
}

void FindReplaceDialog::DestroyDialog() {
    if (hwnd_ && IsWindow(hwnd_)) {
        DestroyWindow(hwnd_);
    }
    hwnd_ = nullptr;
}

void FindReplaceDialog::InitializeControls(HWND dialog) {
    SetDlgItemTextW(dialog, IDC_FIND_TEXT, options_.text.c_str());
    if (replaceMode_) {
        SetDlgItemTextW(dialog, IDC_REPLACE_TEXT, options_.replacement.c_str());
    }
    CheckDlgButton(dialog, IDC_FIND_CASE, options_.matchCase ? BST_CHECKED : BST_UNCHECKED);
    CheckDlgButton(dialog, IDC_FIND_WORD, options_.wholeWord ? BST_CHECKED : BST_UNCHECKED);
    CheckDlgButton(dialog, IDC_FIND_WRAP, options_.wrap ? BST_CHECKED : BST_UNCHECKED);
    CheckRadioButton(
        dialog,
        IDC_FIND_UP,
        IDC_FIND_DOWN,
        options_.reverse ? IDC_FIND_UP : IDC_FIND_DOWN);
}

bool FindReplaceDialog::ReadOptions(HWND dialog, FindOptions* options) const {
    if (!options) {
        return false;
    }
    options->text = ControlText(dialog, IDC_FIND_TEXT);
    options->replacement = replaceMode_ ? ControlText(dialog, IDC_REPLACE_TEXT) : std::wstring();
    options->matchCase = IsDlgButtonChecked(dialog, IDC_FIND_CASE) == BST_CHECKED;
    options->wholeWord = IsDlgButtonChecked(dialog, IDC_FIND_WORD) == BST_CHECKED;
    options->wrap = IsDlgButtonChecked(dialog, IDC_FIND_WRAP) == BST_CHECKED;
    options->reverse = IsDlgButtonChecked(dialog, IDC_FIND_UP) == BST_CHECKED;
    return true;
}

bool FindReplaceDialog::OwnsMessage(HWND target) const {
    if (!target || !hwnd_ || !IsWindow(hwnd_)) {
        return false;
    }
    return target == hwnd_ || IsChild(hwnd_, target) != FALSE;
}

bool FindReplaceDialog::PreTranslate(MSG* message) {
    if (!message || !OwnsMessage(message->hwnd)) {
        return false;
    }
    if (message->message == WM_KEYDOWN && message->wParam == VK_F3) {
        FindOptions options;
        if (ReadOptions(hwnd_, &options) && !options.text.empty() && host_) {
            options_ = options;
            host_->FindNext(options_);
        } else {
            MessageBeep(MB_ICONWARNING);
            SetFocus(GetDlgItem(hwnd_, IDC_FIND_TEXT));
        }
        return true;
    }
    return IsDialogMessageW(hwnd_, message) != FALSE;
}

bool FindReplaceDialog::ReadCurrentOptions(FindOptions* options) const {
    if (!options || !hwnd_ || !IsWindow(hwnd_)) {
        return false;
    }
    return ReadOptions(hwnd_, options);
}

INT_PTR CALLBACK FindReplaceDialog::DialogProc(HWND dialog, UINT message, WPARAM wParam, LPARAM lParam) {
    if (message == WM_INITDIALOG) {
        auto* self = reinterpret_cast<FindReplaceDialog*>(lParam);
        SetWindowLongPtrW(dialog, DWLP_USER, reinterpret_cast<LONG_PTR>(self));
        if (self) {
            self->hwnd_ = dialog;
        }
        return TRUE;
    }

    auto* self = reinterpret_cast<FindReplaceDialog*>(GetWindowLongPtrW(dialog, DWLP_USER));
    if (!self) {
        return FALSE;
    }
    return self->HandleDialogMessage(dialog, message, wParam, lParam);
}

INT_PTR FindReplaceDialog::HandleDialogMessage(
    HWND dialog,
    UINT message,
    WPARAM wParam,
    LPARAM lParam) {
    (void)lParam;

    switch (message) {
    case WM_COMMAND:
        switch (LOWORD(wParam)) {
        case IDOK:
            if (EmptySearch(dialog)) {
                return TRUE;
            }
            ReadOptions(dialog, &options_);
            if (host_) {
                host_->FindNext(options_);
            }
            return TRUE;

        case IDC_REPLACE_BUTTON:
            if (EmptySearch(dialog)) {
                return TRUE;
            }
            ReadOptions(dialog, &options_);
            if (host_) {
                host_->ReplaceCurrent(options_);
            }
            return TRUE;

        case IDC_REPLACE_ALL:
            if (EmptySearch(dialog)) {
                return TRUE;
            }
            ReadOptions(dialog, &options_);
            if (host_) {
                host_->ReplaceAll(options_);
            }
            return TRUE;

        case IDCANCEL:
            DestroyWindow(dialog);
            return TRUE;

        default:
            break;
        }
        break;

    case WM_CLOSE:
        DestroyWindow(dialog);
        return TRUE;

    case WM_NCDESTROY:
        if (hwnd_ == dialog) {
            hwnd_ = nullptr;
        }
        break;

    default:
        break;
    }
    return FALSE;
}

void GoToDialog::Show(HINSTANCE instance, HWND owner, NoteDialogHost* host) {
    if (!instance || !host) {
        return;
    }
    DialogBoxParamW(
        instance,
        MAKEINTRESOURCEW(IDD_GOTO),
        owner,
        DialogProc,
        reinterpret_cast<LPARAM>(host));
}

INT_PTR CALLBACK GoToDialog::DialogProc(HWND dialog, UINT message, WPARAM wParam, LPARAM lParam) {
    if (message == WM_INITDIALOG) {
        auto* host = reinterpret_cast<NoteDialogHost*>(lParam);
        SetWindowLongPtrW(dialog, DWLP_USER, reinterpret_cast<LONG_PTR>(host));
        if (host) {
            int line = host->CurrentLine();
            if (line < 1) {
                line = 1;
            }
            SetDlgItemInt(dialog, IDC_GOTO_LINE, static_cast<UINT>(line), FALSE);
            SendDlgItemMessageW(dialog, IDC_GOTO_LINE, EM_SETSEL, 0, -1);
        }
        return TRUE;
    }

    auto* host = reinterpret_cast<NoteDialogHost*>(GetWindowLongPtrW(dialog, DWLP_USER));
    if (!host) {
        return FALSE;
    }

    if (message == WM_COMMAND) {
        switch (LOWORD(wParam)) {
        case IDOK: {
            BOOL ok = FALSE;
            UINT line = GetDlgItemInt(dialog, IDC_GOTO_LINE, &ok, FALSE);
            if (!ok || line == 0) {
                MessageBeep(MB_ICONWARNING);
                SetFocus(GetDlgItem(dialog, IDC_GOTO_LINE));
                return TRUE;
            }
            int count = host->LineCount();
            if (count < 1) {
                count = 1;
            }
            if (line > static_cast<UINT>(count)) {
                line = static_cast<UINT>(count);
            }
            host->GoToLine(static_cast<int>(line));
            EndDialog(dialog, 1);
            return TRUE;
        }
        case IDCANCEL:
            EndDialog(dialog, 0);
            return TRUE;
        default:
            break;
        }
    } else if (message == WM_CLOSE) {
        EndDialog(dialog, 0);
        return TRUE;
    }

    return FALSE;
}

} // namespace wxnoteapp
