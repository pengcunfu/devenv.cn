#pragma once

#include <string>

#include "wxaudio/Lyrics.h"

namespace LyricsFile {
bool LoadForAudio(const std::wstring& audioPath, Lyrics& lyrics);
}
