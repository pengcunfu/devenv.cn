#pragma once

#include <cstdint>
#include <string>
#include <vector>

struct LyricLine {
    int64_t timestampMs = 0;
    std::wstring text;
};

struct Lyrics {
    std::vector<LyricLine> lines;

    bool Empty() const { return lines.empty(); }
};

inline int FindLyricIndex(const Lyrics& lyrics, int64_t positionMs) {
    int low = 0;
    int high = static_cast<int>(lyrics.lines.size()) - 1;
    int result = -1;
    while (low <= high) {
        const int mid = low + (high - low) / 2;
        if (lyrics.lines[static_cast<size_t>(mid)].timestampMs <= positionMs) {
            result = mid;
            low = mid + 1;
        } else {
            high = mid - 1;
        }
    }
    return result;
}
