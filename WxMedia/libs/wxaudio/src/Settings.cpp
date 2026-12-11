#include "wxaudio/Settings.h"

#include <windows.h>

#include "wxcore/WindowPlacement.h"

namespace {

constexpr wchar_t kKey[] = L"Software\\WxMusic\\Player";

bool ReadDword(HKEY key, const wchar_t* name, DWORD* value) {
    DWORD type = 0;
    DWORD size = sizeof(DWORD);
    return RegQueryValueExW(key, name, nullptr, &type, reinterpret_cast<LPBYTE>(value), &size) == ERROR_SUCCESS &&
           type == REG_DWORD;
}

void WriteDword(HKEY key, const wchar_t* name, DWORD value) {
    RegSetValueExW(key, name, 0, REG_DWORD, reinterpret_cast<const BYTE*>(&value), sizeof(value));
}

} // namespace

void Settings::Load() {
    HKEY key = nullptr;
    if (RegOpenKeyExW(HKEY_CURRENT_USER, kKey, 0, KEY_READ, &key) != ERROR_SUCCESS) {
        return;
    }

    DWORD value = 0;
    if (ReadDword(key, L"Volume", &value)) {
        volume = static_cast<int>(value > 100 ? 100 : value);
    }
    if (ReadDword(key, L"Muted", &value)) {
        muted = value != 0;
    }
    if (ReadDword(key, L"PlayMode", &value) && value <= 3) {
        mode = static_cast<PlayMode>(value);
    }

    DWORD lyricsX = 0;
    DWORD lyricsY = 0;
    if (ReadDword(key, L"LyricsX", &lyricsX) && ReadDword(key, L"LyricsY", &lyricsY)) {
        this->lyricsX = static_cast<int>(static_cast<LONG>(lyricsX));
        this->lyricsY = static_cast<int>(static_cast<LONG>(lyricsY));
        hasLyricsPosition = true;
    }
    if (ReadDword(key, L"LyricsLocked", &value)) {
        lyricsLocked = value != 0;
    }
    RegCloseKey(key);

    wxcore::WindowPlacementState placement{};
    if (wxcore::LoadWindowPlacement(kKey, &placement)) {
        if (placement.hasWindowRect) {
            windowRect = placement.windowRect;
            hasWindowRect = true;
        }
        showCmd = placement.showCmd;
    }
}

void Settings::Save(HWND window) {
    HKEY key = nullptr;
    if (RegCreateKeyExW(HKEY_CURRENT_USER, kKey, 0, nullptr, 0, KEY_WRITE, nullptr, &key, nullptr) != ERROR_SUCCESS) {
        return;
    }

    WriteDword(key, L"Volume", static_cast<DWORD>(volume));
    WriteDword(key, L"Muted", muted ? 1 : 0);
    WriteDword(key, L"PlayMode", static_cast<DWORD>(mode));
    if (hasLyricsPosition) {
        WriteDword(key, L"LyricsX", static_cast<DWORD>(lyricsX));
        WriteDword(key, L"LyricsY", static_cast<DWORD>(lyricsY));
    }
    WriteDword(key, L"LyricsLocked", lyricsLocked ? 1 : 0);
    RegCloseKey(key);

    wxcore::SaveWindowPlacement(kKey, window);
}
