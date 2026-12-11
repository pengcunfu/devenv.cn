#pragma once

#include <windows.h>

#include <string>

namespace wxnoteapp {

struct FindOptions {
    std::wstring text;
    std::wstring replacement;
    bool matchCase = false;
    bool wholeWord = false;
    bool wrap = true;
    bool reverse = false;
};

class NoteDialogHost {
public:
    virtual ~NoteDialogHost() = default;

    virtual std::wstring SelectedTextForFind() = 0;
    virtual bool FindNext(const FindOptions& options) = 0;
    virtual bool ReplaceCurrent(const FindOptions& options) = 0;
    virtual int ReplaceAll(const FindOptions& options) = 0;
    virtual void GoToLine(int line) = 0;
    virtual int LineCount() const = 0;
    virtual int CurrentLine() const = 0;
};

class FindReplaceDialog {
public:
    FindReplaceDialog(HINSTANCE instance, HWND owner, NoteDialogHost* host);
    ~FindReplaceDialog();

    FindReplaceDialog(const FindReplaceDialog&) = delete;
    FindReplaceDialog& operator=(const FindReplaceDialog&) = delete;

    void Show(bool replaceMode);
    void Hide();
    bool Visible() const;
    bool OwnsMessage(HWND target) const;
    bool PreTranslate(MSG* message);
    bool ReadCurrentOptions(FindOptions* options) const;
    HWND Hwnd() const { return hwnd_; }

private:
    static INT_PTR CALLBACK DialogProc(HWND dialog, UINT message, WPARAM wParam, LPARAM lParam);
    INT_PTR HandleDialogMessage(HWND dialog, UINT message, WPARAM wParam, LPARAM lParam);
    bool ReadOptions(HWND dialog, FindOptions* options) const;
    void InitializeControls(HWND dialog);
    void DestroyDialog();

    HINSTANCE instance_ = nullptr;
    HWND owner_ = nullptr;
    NoteDialogHost* host_ = nullptr;
    HWND hwnd_ = nullptr;
    bool replaceMode_ = false;
    FindOptions options_;
};

class GoToDialog {
public:
    static void Show(HINSTANCE instance, HWND owner, NoteDialogHost* host);

private:
    static INT_PTR CALLBACK DialogProc(HWND dialog, UINT message, WPARAM wParam, LPARAM lParam);
};

} // namespace wxnoteapp
