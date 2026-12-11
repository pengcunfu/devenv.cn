#pragma once

#include <windows.h>

#include <string>
#include <vector>

namespace wxnoteapp {

constexpr wchar_t kSettingsKey[] = L"Software\\WxNote\\Editor";
constexpr size_t kRecentFileLimit = 10;

struct EditorSettings {
    std::wstring fontFace = L"Consolas";
    int fontPointTenths = 110;
    int fontWeight = FW_NORMAL;
    bool fontItalic = false;
    BYTE fontCharset = DEFAULT_CHARSET;
    bool wordWrap = true;
    int zoomPercent = 100;
    bool statusBar = true;
    std::vector<std::wstring> recentFiles;
};

void LoadEditorSettings(EditorSettings* settings);
void SaveEditorSettings(const EditorSettings& settings);

} // namespace wxnoteapp
