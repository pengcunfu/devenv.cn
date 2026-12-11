#include "wxaudio/LyricsParser.h"

#include <algorithm>
#include <cstddef>
#include <cstdint>
#include <cwchar>
#include <string>
#include <vector>

namespace {

bool IsSpace(wchar_t ch) {
    return ch == L' ' || ch == L'\t' || ch == L'\r' || ch == L'\n';
}

std::wstring Trim(const std::wstring& text) {
    size_t begin = 0;
    size_t end = text.size();
    while (begin < end && IsSpace(text[begin])) {
        ++begin;
    }
    while (end > begin && IsSpace(text[end - 1])) {
        --end;
    }
    return text.substr(begin, end - begin);
}

bool ParseTimeTag(const std::wstring& tag, int64_t& timestampMs) {
    const size_t colon = tag.find(L':');
    if (colon == std::wstring::npos || colon == 0) {
        return false;
    }

    int minutes = 0;
    int seconds = 0;
    int millis = 0;

    const std::wstring minuteText = tag.substr(0, colon);
    try {
        size_t used = 0;
        minutes = std::stoi(minuteText, &used);
        if (used != minuteText.size()) {
            return false;
        }
    } catch (...) {
        return false;
    }

    const std::wstring rest = tag.substr(colon + 1);
    size_t dot = rest.find(L'.');
    if (dot == std::wstring::npos) {
        dot = rest.find(L',');
    }

    const std::wstring secondText = dot == std::wstring::npos ? rest : rest.substr(0, dot);
    try {
        size_t used = 0;
        seconds = std::stoi(secondText, &used);
        if (used != secondText.size()) {
            return false;
        }
    } catch (...) {
        return false;
    }

    if (dot != std::wstring::npos) {
        const std::wstring fraction = rest.substr(dot + 1);
        if (!fraction.empty() && fraction.size() <= 3) {
            std::wstring digits = fraction;
            while (digits.size() < 3) {
                digits.push_back(L'0');
            }
            try {
                millis = std::stoi(digits);
            } catch (...) {
                millis = 0;
            }
        } else if (fraction.size() > 3) {
            try {
                millis = std::stoi(fraction.substr(0, 3));
            } catch (...) {
                millis = 0;
            }
        }
    }

    timestampMs = (static_cast<int64_t>(minutes) * 60 + seconds) * 1000 + millis;
    return true;
}

bool ParseOffsetTag(const std::wstring& tag, int64_t& offsetMs) {
    constexpr wchar_t kPrefix[] = L"offset:";
    constexpr size_t kPrefixLength = 7;
    if (tag.size() <= kPrefixLength || wcsncmp(tag.c_str(), kPrefix, kPrefixLength) != 0) {
        return false;
    }
    try {
        offsetMs = std::stoll(tag.substr(kPrefixLength));
        return true;
    } catch (...) {
        return false;
    }
}

} // namespace

Lyrics ParseLyrics(const std::wstring& text) {
    Lyrics result;
    std::vector<LyricLine> rawLines;
    int64_t offsetMs = 0;

    size_t position = 0;
    while (position <= text.size()) {
        size_t end = text.find(L'\n', position);
        if (end == std::wstring::npos) {
            end = text.size();
        }
        std::wstring line = text.substr(position, end - position);
        position = end + 1;

        if (!line.empty() && line.back() == L'\r') {
            line.pop_back();
        }
        if (line.empty()) {
            continue;
        }

        std::vector<int64_t> timestamps;
        size_t cursor = 0;
        while (cursor < line.size() && line[cursor] == L'[') {
            const size_t close = line.find(L']', cursor + 1);
            if (close == std::wstring::npos) {
                break;
            }
            const std::wstring tag = line.substr(cursor + 1, close - cursor - 1);
            int64_t value = 0;
            if (ParseOffsetTag(tag, value)) {
                offsetMs = value;
            } else if (ParseTimeTag(tag, value)) {
                timestamps.push_back(value);
            }
            cursor = close + 1;
        }

        const std::wstring content = Trim(line.substr(cursor));
        if (content.empty() || timestamps.empty()) {
            continue;
        }

        for (int64_t timestamp : timestamps) {
            rawLines.push_back(LyricLine{timestamp, content});
        }
    }

    for (LyricLine& line : rawLines) {
        line.timestampMs -= offsetMs;
        if (line.timestampMs < 0) {
            line.timestampMs = 0;
        }
    }

    std::stable_sort(
        rawLines.begin(), rawLines.end(),
        [](const LyricLine& left, const LyricLine& right) {
            return left.timestampMs < right.timestampMs;
        });

    result.lines = std::move(rawLines);
    return result;
}
