#include "wxaudio/PlaylistModel.h"

#include <algorithm>

PlaylistModel::PlaylistModel() : rng_(std::random_device{}()) {
}

void PlaylistModel::Append(Track track) {
    tracks_.push_back(std::move(track));
    if (current_ < 0 && !tracks_.empty()) {
        current_ = 0;
    }
}

void PlaylistModel::Insert(size_t index, Track track) {
    if (index > tracks_.size()) {
        index = tracks_.size();
    }
    tracks_.insert(tracks_.begin() + static_cast<std::ptrdiff_t>(index), std::move(track));
    if (current_ >= 0 && static_cast<int>(index) <= current_) {
        ++current_;
    }
    if (current_ < 0 && !tracks_.empty()) {
        current_ = 0;
    }
}

void PlaylistModel::Remove(size_t index) {
    if (index >= tracks_.size()) {
        return;
    }
    tracks_.erase(tracks_.begin() + static_cast<std::ptrdiff_t>(index));
    if (tracks_.empty()) {
        current_ = -1;
        history_.clear();
        return;
    }
    if (current_ > static_cast<int>(index)) {
        --current_;
    } else if (current_ == static_cast<int>(index)) {
        if (current_ >= static_cast<int>(tracks_.size())) {
            current_ = static_cast<int>(tracks_.size()) - 1;
        }
    }
    for (int& h : history_) {
        if (h > static_cast<int>(index)) {
            --h;
        } else if (h == static_cast<int>(index)) {
            h = -1;
        }
    }
    history_.erase(std::remove(history_.begin(), history_.end(), -1), history_.end());
}

void PlaylistModel::Clear() {
    tracks_.clear();
    current_ = -1;
    history_.clear();
}

Track* PlaylistModel::MutableAt(size_t index) {
    if (index >= tracks_.size()) {
        return nullptr;
    }
    return &tracks_[index];
}

void PlaylistModel::SetCurrent(int index) {
    if (index >= 0 && index < static_cast<int>(tracks_.size())) {
        current_ = index;
    }
}

const Track* PlaylistModel::CurrentTrack() const {
    if (current_ >= 0 && current_ < static_cast<int>(tracks_.size())) {
        return &tracks_[current_];
    }
    return nullptr;
}

void PlaylistModel::SetMode(PlayMode mode) {
    mode_ = mode;
    history_.clear();
}

int PlaylistModel::RandomDifferent(int avoid) const {
    const int count = static_cast<int>(tracks_.size());
    if (count <= 1) {
        return 0;
    }
    std::uniform_int_distribution<int> dist(0, count - 2);
    int value = dist(rng_);
    if (value >= avoid) {
        ++value;
    }
    return value;
}

int PlaylistModel::NextIndex(bool fromEnded) {
    const int count = static_cast<int>(tracks_.size());
    if (count == 0) {
        return -1;
    }
    if (current_ < 0) {
        return 0;
    }

    switch (mode_) {
    case PlayMode::Single:
        return current_;

    case PlayMode::Random: {
        history_.push_back(current_);
        if (history_.size() > 100) {
            history_.erase(history_.begin());
        }
        return RandomDifferent(current_);
    }

    case PlayMode::Loop:
        return (current_ + 1) % count;

    case PlayMode::Order:
    default:
        if (current_ + 1 < count) {
            return current_ + 1;
        }
        return fromEnded ? -1 : -1;
    }
}

int PlaylistModel::PrevIndex() {
    const int count = static_cast<int>(tracks_.size());
    if (count == 0) {
        return -1;
    }
    if (current_ < 0) {
        return 0;
    }

    switch (mode_) {
    case PlayMode::Single:
        return current_;

    case PlayMode::Random:
        if (!history_.empty()) {
            const int value = history_.back();
            history_.pop_back();
            if (value >= 0 && value < count) {
                return value;
            }
        }
        return RandomDifferent(current_);

    case PlayMode::Loop:
        return current_ == 0 ? count - 1 : current_ - 1;

    case PlayMode::Order:
    default:
        return current_ == 0 ? 0 : current_ - 1;
    }
}
