#include "wxaudio/PlaylistStore.h"

#include <windows.h>
#include <shlobj.h>

#include <filesystem>
#include <fstream>
#include <sstream>
#include <string>
#include <vector>

#include "wxcore/Utf.h"
#include "wxcore/Log.h"

namespace {

std::filesystem::path PlaylistPath() {
    wchar_t appData[MAX_PATH] = {};
    if (FAILED(SHGetFolderPathW(nullptr, CSIDL_APPDATA, nullptr, SHGFP_TYPE_CURRENT, appData))) {
        return {};
    }
    std::filesystem::path dir = std::filesystem::path(appData) / L"WxMusic";
    std::error_code ec;
    std::filesystem::create_directories(dir, ec);
    return dir / L"playlist.wxpl";
}

std::string Escape(const std::wstring& value) {
    const std::string utf8 = WideToUtf8(value);
    std::string result;
    result.reserve(utf8.size());
    for (char ch : utf8) {
        switch (ch) {
        case '\\': result += "\\\\"; break;
        case '\t': result += "\\t"; break;
        case '\n': result += "\\n"; break;
        case '\r': result += "\\r"; break;
        default: result.push_back(ch); break;
        }
    }
    return result;
}

std::wstring Unescape(const std::string& value) {
    std::string text;
    text.reserve(value.size());
    for (size_t i = 0; i < value.size(); ++i) {
        if (value[i] == '\\' && i + 1 < value.size()) {
            switch (value[++i]) {
            case '\\': text.push_back('\\'); break;
            case 't': text.push_back('\t'); break;
            case 'n': text.push_back('\n'); break;
            case 'r': text.push_back('\r'); break;
            default: text.push_back(value[i]); break;
            }
        } else {
            text.push_back(value[i]);
        }
    }
    return Utf8ToWide(text);
}

std::vector<std::string> Split(const std::string& line, char separator) {
    std::vector<std::string> parts;
    std::string part;
    for (char ch : line) {
        if (ch == separator) {
            parts.push_back(part);
            part.clear();
        } else {
            part.push_back(ch);
        }
    }
    parts.push_back(part);
    return parts;
}

} // namespace

namespace PlaylistStore {

bool Load(PlaylistModel& playlist) {
    const std::filesystem::path path = PlaylistPath();
    std::ifstream input(path, std::ios::binary);
    if (!input) {
        LogLine(L"PlaylistStore::Load open failed");
        return false;
    }

    std::string line;
    if (!std::getline(input, line) || line != "WXPL1") {
        LogLine(L"PlaylistStore::Load bad header");
        return false;
    }

    while (std::getline(input, line)) {
        if (!line.empty() && line.back() == '\r') {
            line.pop_back();
        }
        if (line.empty()) {
            continue;
        }
        const std::vector<std::string> parts = Split(line, '\t');
        if (parts.size() < 5) {
            continue;
        }
        Track track;
        track.source = Unescape(parts[0]);
        track.title = Unescape(parts[1]);
        track.artist = Unescape(parts[2]);
        track.album = Unescape(parts[3]);
        try {
            track.durationMs = std::stoll(parts[4]);
        } catch (...) {
            track.durationMs = 0;
        }
        if (!track.source.empty()) {
            playlist.Append(std::move(track));
        }
    }
    LogLine(L"PlaylistStore::Load size=" + std::to_wstring(playlist.Size()));
    return playlist.Size() > 0;
}

bool Save(const PlaylistModel& playlist) {
    const std::filesystem::path path = PlaylistPath();
    if (path.empty()) {
        return false;
    }

    std::ofstream output(path, std::ios::binary | std::ios::trunc);
    if (!output) {
        return false;
    }
    output << "WXPL1\n";
    for (size_t i = 0; i < playlist.Size(); ++i) {
        const Track& track = playlist.At(i);
        output << Escape(track.source) << '\t'
               << Escape(track.title) << '\t'
               << Escape(track.artist) << '\t'
               << Escape(track.album) << '\t'
               << track.durationMs << '\n';
    }
    return output.good();
}

} // namespace PlaylistStore
