#pragma once

#include <windows.h>

constexpr UINT WM_APP_PLAYER_EVENT = WM_APP + 1;
constexpr UINT WM_APP_FOLDER_SCAN_DONE = WM_APP + 2;

enum class PlayerEventType : WPARAM {
    LoadedMetadata = 1,
    CanPlay,
    Playing,
    Paused,
    Ended,
    Error,
    DurationChanged
};
