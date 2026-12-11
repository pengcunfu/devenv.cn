#pragma once

#include <string>

#include "wxaudio/Track.h"

namespace ShellMetadata {
bool Read(const std::wstring& path, Track& track);
}
