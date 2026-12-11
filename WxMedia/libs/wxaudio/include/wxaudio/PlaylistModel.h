#pragma once

#include <cstddef>
#include <random>
#include <vector>

#include "wxaudio/PlayMode.h"
#include "wxaudio/Track.h"

class PlaylistModel {
public:
    PlaylistModel();

    void Append(Track track);
    void Insert(size_t index, Track track);
    void Remove(size_t index);
    void Clear();

    size_t Size() const { return tracks_.size(); }
    bool Empty() const { return tracks_.empty(); }
    const Track& At(size_t index) const { return tracks_[index]; }
    Track* MutableAt(size_t index);

    int CurrentIndex() const { return current_; }
    void SetCurrent(int index);
    const Track* CurrentTrack() const;

    PlayMode Mode() const { return mode_; }
    void SetMode(PlayMode mode);

    // Returns -1 when no next track should be played.
    int NextIndex(bool fromEnded);
    int PrevIndex();

private:
    int RandomDifferent(int avoid) const;

    std::vector<Track> tracks_;
    int current_ = -1;
    PlayMode mode_ = PlayMode::Order;
    std::vector<int> history_;
    mutable std::mt19937 rng_;
};
