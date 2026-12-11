#include "NoteSettings.h"

#include <algorithm>
#include <cwchar>

namespace {

DWORD ReadDword(HKEY key, const wchar_t* name, DWORD fallback) {
    DWORD type = 0;
    DWORD value = 0;
    DWORD size = sizeof(value);
    if (RegQueryValueExW(
            key,
            name,
            nullptr,
            &type,
            reinterpret_cast<LPBYTE>(&value),
            &size) != ERROR_SUCCESS ||
        type != REG_DWORD || size != sizeof(value)) {
        return fallback;
    }
    return value;
}

void WriteDword(HKEY key, const wchar_t* name, DWORD value) {
    RegSetValueExW(
        key,
        name,
        0,
        REG_DWORD,
        reinterpret_cast<const BYTE*>(&value),
        sizeof(value));
}

void ReadRecentFiles(HKEY key, std::vector<std::wstring>* recent) {
    recent->clear();
    DWORD type = 0;
    DWORD bytes = 0;
    if (RegQueryValueExW(key, L"Recent", nullptr, &type, nullptr, &bytes) != ERROR_SUCCESS ||
        type != REG_MULTI_SZ || bytes < 2 * sizeof(wchar_t)) {
        return;
    }

    std::vector<wchar_t> data(bytes / sizeof(wchar_t) + 1, L'\0');
    DWORD read = bytes;
    if (RegQueryValueExW(
            key,
            L"Recent",
            nullptr,
            &type,
            reinterpret_cast<LPBYTE>(data.data()),
            &read) != ERROR_SUCCESS) {
        return;
    }

    size_t start = 0;
    for (size_t i = 0; i < data.size(); ++i) {
        if (data[i] != L'\0') {
            continue;
        }
        if (i > start) {
            recent->emplace_back(data.data() + start, i - start);
            if (recent->size() >= wxnoteapp::kRecentFileLimit) {
                break;
            }
        }
        start = i + 1;
    }
}

void WriteRecentFiles(HKEY key, const std::vector<std::wstring>& recent) {
    std::vector<wchar_t> data;
    for (const std::wstring& path : recent) {
        if (path.empty()) {
            continue;
        }
        data.insert(data.end(), path.begin(), path.end());
        data.push_back(L'\0');
    }
    data.push_back(L'\0');

    RegSetValueExW(
        key,
        L"Recent",
        0,
        REG_MULTI_SZ,
        reinterpret_cast<const BYTE*>(data.data()),
        static_cast<DWORD>(data.size() * sizeof(wchar_t)));
}

} // namespace

namespace wxnoteapp {

void LoadEditorSettings(EditorSettings* settings) {
    if (!settings) {
        return;
    }
    *settings = EditorSettings{};

    HKEY key = nullptr;
    if (RegOpenKeyExW(HKEY_CURRENT_USER, kSettingsKey, 0, KEY_READ, &key) != ERROR_SUCCESS) {
        return;
    }

    wchar_t face[LF_FACESIZE] = {};
    DWORD faceType = 0;
    DWORD faceBytes = sizeof(face);
    if (RegQueryValueExW(
            key,
            L"FontFace",
            nullptr,
            &faceType,
            reinterpret_cast<LPBYTE>(face),
            &faceBytes) == ERROR_SUCCESS &&
        faceType == REG_SZ &&
        face[0] != L'\0') {
        settings->fontFace.assign(face, wcsnlen(face, LF_FACESIZE));
    }

    settings->fontPointTenths = static_cast<int>(ReadDword(key, L"FontPointTenths", 110));
    settings->fontWeight = static_cast<int>(ReadDword(key, L"FontWeight", FW_NORMAL));
    settings->fontItalic = ReadDword(key, L"FontItalic", 0) != 0;
    settings->fontCharset = static_cast<BYTE>(ReadDword(key, L"FontCharset", DEFAULT_CHARSET));
    settings->wordWrap = ReadDword(key, L"WordWrap", 1) != 0;
    settings->zoomPercent = static_cast<int>(ReadDword(key, L"Zoom", 100));
    settings->statusBar = ReadDword(key, L"StatusBar", 1) != 0;
    ReadRecentFiles(key, &settings->recentFiles);

    RegCloseKey(key);

    if (settings->fontFace.empty()) {
        settings->fontFace = L"Consolas";
    }
    settings->fontPointTenths = std::clamp(settings->fontPointTenths, 40, 720);
    if (settings->fontWeight <= 0) {
        settings->fontWeight = FW_NORMAL;
    }
    settings->fontWeight = std::clamp(settings->fontWeight, 1, 1000);
    settings->zoomPercent = std::clamp(settings->zoomPercent, 10, 500);
}

void SaveEditorSettings(const EditorSettings& settings) {
    HKEY key = nullptr;
    if (RegCreateKeyExW(
            HKEY_CURRENT_USER,
            kSettingsKey,
            0,
            nullptr,
            0,
            KEY_WRITE,
            nullptr,
            &key,
            nullptr) != ERROR_SUCCESS) {
        return;
    }

    const std::wstring& face = settings.fontFace.empty() ? L"Consolas" : settings.fontFace;
    RegSetValueExW(
        key,
        L"FontFace",
        0,
        REG_SZ,
        reinterpret_cast<const BYTE*>(face.c_str()),
        static_cast<DWORD>((face.size() + 1) * sizeof(wchar_t)));

    WriteDword(key, L"FontPointTenths", static_cast<DWORD>(std::clamp(settings.fontPointTenths, 40, 720)));
    WriteDword(key, L"FontWeight", static_cast<DWORD>(settings.fontWeight));
    WriteDword(key, L"FontItalic", settings.fontItalic ? 1 : 0);
    WriteDword(key, L"FontCharset", settings.fontCharset);
    WriteDword(key, L"WordWrap", settings.wordWrap ? 1 : 0);
    WriteDword(key, L"Zoom", static_cast<DWORD>(std::clamp(settings.zoomPercent, 10, 500)));
    WriteDword(key, L"StatusBar", settings.statusBar ? 1 : 0);
    WriteRecentFiles(key, settings.recentFiles);

    RegCloseKey(key);
}

} // namespace wxnoteapp
