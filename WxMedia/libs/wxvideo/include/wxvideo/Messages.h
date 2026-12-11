#pragma once

#include <windows.h>

namespace wxvideo {

constexpr UINT WM_APP_VIDEO_EVENT = WM_APP + 20;

enum class VideoEventType : WPARAM {
    LoadedMetadata = 1,
    CanPlay,
    Playing,
    Paused,
    Ended,
    Error,
    DurationChanged
};

} // namespace wxvideo
