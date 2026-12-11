#pragma once

#include <windows.h>

#include "wxaudio/PlayMode.h"

struct Settings {
    int volume = 100;
    bool muted = false;
    PlayMode mode = PlayMode::Order;
    RECT windowRect{};
    bool hasWindowRect = false;
    int showCmd = SW_SHOWNORMAL;

    int lyricsX = 0;
    int lyricsY = 0;
    bool hasLyricsPosition = false;
    bool lyricsLocked = false;

    void Load();
    void Save(HWND window);
};
