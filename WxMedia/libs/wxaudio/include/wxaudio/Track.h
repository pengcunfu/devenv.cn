#pragma once

#include <filesystem>
#include <string>

struct Track {
    std::wstring source;
    std::wstring title;
    std::wstring artist;
    std::wstring album;
    long long durationMs = 0;
    bool isUrl = false;
    bool missing = false;
};

inline std::wstring TrackDisplayTitle(const Track& track) {
    if (!track.title.empty()) {
        return track.title;
    }
    if (track.source.empty()) {
        return L"未在播放";
    }
    if (track.isUrl) {
        const size_t pos = track.source.find_last_of(L"/\\");
        return pos == std::wstring::npos ? track.source : track.source.substr(pos + 1);
    }
    std::filesystem::path path(track.source);
    std::wstring stem = path.stem().wstring();
    return stem.empty() ? path.filename().wstring() : stem;
}

inline std::wstring TrackArtistLine(const Track& track) {
    if (!track.artist.empty() && !track.album.empty()) {
        return track.artist + L" · " + track.album;
    }
    if (!track.artist.empty()) {
        return track.artist;
    }
    return track.album;
}
