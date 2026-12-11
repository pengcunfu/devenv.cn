#pragma once

#include "wxaudio/PlaylistModel.h"

namespace PlaylistStore {
bool Load(PlaylistModel& playlist);
bool Save(const PlaylistModel& playlist);
}
