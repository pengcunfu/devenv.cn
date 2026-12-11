#pragma once

#include <windows.h>
#include <richedit.h>
#include <shellapi.h>

#include <memory>
#include <string>
#include <vector>

#include "NoteDialogs.h"
#include "NoteSettings.h"
#include "wxnote/TextFile.h"
#include "wxui/Theme.h"

class NoteWindow final : public wxnoteapp::NoteDialogHost {
public:
    explicit NoteWindow(HINSTANCE instance);
    ~NoteWindow() override;

    NoteWindow(const NoteWindow&) = delete;
    NoteWindow& operator=(const NoteWindow&) = delete;

    bool Create();
    void Show(int command);
    void OpenFromCommandLine(const std::wstring& commandLine);
    void HandleCopyData(const std::wstring& path);
    bool PreTranslateMessage(MSG* message);
    HWND Hwnd() const { return window_; }
    static const wchar_t* ClassName();

private:
    static LRESULT CALLBACK WndProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam);
    static LRESULT CALLBACK EditorSubclassProc(
        HWND window,
        UINT message,
        WPARAM wParam,
        LPARAM lParam,
        UINT_PTR subclassId,
        DWORD_PTR refData);

    LRESULT HandleMessage(UINT message, WPARAM wParam, LPARAM lParam);

    bool CreateEditor();
    bool CreateStatusBar();
    HMENU BuildMenu();
    void CreateUiFont();
    void DeleteUiFont();
    void DetectTheme();
    void Layout();
    void UpdateStatusParts();
    void SetStatusPart(int part, const std::wstring& text);
    void SetStatusMessage(const std::wstring& text);
    void UpdateStatus();
    void UpdateTitle();
    void UpdateMenuState();

    int Dpi() const;
    int Scale(int value) const;

    void ApplyEditorFormat();
    void ApplyEditorColors();
    void ApplyWordWrap();
    bool ApplyZoom(int percent);
    void ZoomBy(int delta);
    void SetEditorText(const std::wstring& text);
    std::wstring EditorText() const;
    void SetModified(bool modified);

    LONG TextLength() const;
    LONG CurrentLineIndex() const;
    wchar_t CharAt(LONG position) const;
    std::wstring SelectedText() const;
    bool SelectMatch(const CHARRANGE& range);

    void NewDocument();
    bool OpenFileDialog();
    bool OpenPath(const std::wstring& path);
    bool LoadFile(const std::wstring& path);
    bool SaveDocument();
    bool SaveAs();
    bool WriteToPath(const std::wstring& path);
    bool PromptSaveChanges();
    void AddRecentFile(const std::wstring& path);
    void RebuildRecentMenu();
    void OpenRecent(size_t index);
    void SetDefaultNote();
    void ShowAbout();

    bool SelectionMatches(const wxnoteapp::FindOptions& options);

    void ShowFindDialog(bool replaceMode);
    void OnFindNextCommand();
    void InsertDateTime();
    void ChooseFontDialog();
    void SetEncoding(wxnote::TextEncoding encoding);
    void SetLineEnding(wxnote::LineEnding ending);
    void OnCommand(UINT id);

    void OnEditorChange();
    void OnEditorPaste();
    void OnDropFiles(HDROP drop);
    void OnCopyData(const COPYDATASTRUCT* data);
    void OnThemeChanged();

    void LoadSettings();
    void SaveSettings();

    // NoteDialogHost
    std::wstring SelectedTextForFind() override;
    bool FindNext(const wxnoteapp::FindOptions& options) override;
    bool ReplaceCurrent(const wxnoteapp::FindOptions& options) override;
    int ReplaceAll(const wxnoteapp::FindOptions& options) override;
    void GoToLine(int line) override;
    int LineCount() const override;
    int CurrentLine() const override;

    HINSTANCE instance_ = nullptr;
    HWND window_ = nullptr;
    HWND editor_ = nullptr;
    HWND status_ = nullptr;
    HMODULE richEditLib_ = nullptr;
    HMENU menu_ = nullptr;
    HMENU editMenu_ = nullptr;
    HMENU formatMenu_ = nullptr;
    HMENU viewMenu_ = nullptr;
    HMENU recentMenu_ = nullptr;
    HMENU encodingMenu_ = nullptr;
    HMENU eolMenu_ = nullptr;
    HACCEL accel_ = nullptr;
    HFONT fontUi_ = nullptr;
    HFONT fontEditor_ = nullptr;

    wxui::Theme theme_{};
    int dpi_ = 96;

    std::wstring path_;
    wxnote::TextEncoding encoding_ = wxnote::TextEncoding::Utf8;
    wxnote::LineEnding lineEnding_ = wxnote::LineEnding::Crlf;
    bool readOnly_ = false;
    bool modified_ = false;
    bool suppressNotifications_ = false;

    wxnoteapp::EditorSettings settings_;
    std::unique_ptr<wxnoteapp::FindReplaceDialog> findDialog_;
    wxnoteapp::FindOptions lastFind_;
};
