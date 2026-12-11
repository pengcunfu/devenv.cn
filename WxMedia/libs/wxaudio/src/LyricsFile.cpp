#include "wxaudio/LyricsFile.h"

#include <windows.h>

#include <cstring>
#include <filesystem>
#include <fstream>
#include <iterator>
#include <string>
#include <vector>

#include "wxaudio/LyricsParser.h"

namespace {

std::wstring DecodeText(const std::string& bytes) {
    if (bytes.size() >= 3 &&
        static_cast<unsigned char>(bytes[0]) == 0xEF &&
        static_cast<unsigned char>(bytes[1]) == 0xBB &&
        static_cast<unsigned char>(bytes[2]) == 0xBF) {
        const int size = MultiByteToWideChar(
            CP_UTF8, 0, bytes.data() + 3, static_cast<int>(bytes.size() - 3), nullptr, 0);
        if (size > 0) {
            std::wstring text(static_cast<size_t>(size), L'\0');
            MultiByteToWideChar(CP_UTF8, 0, bytes.data() + 3, static_cast<int>(bytes.size() - 3),
                                text.data(), size);
            return text;
        }
    }

    if (bytes.size() >= 2 &&
        static_cast<unsigned char>(bytes[0]) == 0xFF &&
        static_cast<unsigned char>(bytes[1]) == 0xFE) {
        const size_t count = (bytes.size() - 2) / sizeof(wchar_t);
        std::wstring text(count, L'\0');
        if (count > 0) {
            memcpy(text.data(), bytes.data() + 2, count * sizeof(wchar_t));
        }
        return text;
    }

    if (bytes.size() >= 2 &&
        static_cast<unsigned char>(bytes[0]) == 0xFE &&
        static_cast<unsigned char>(bytes[1]) == 0xFF) {
        const size_t count = (bytes.size() - 2) / 2;
        std::wstring text(count, L'\0');
        for (size_t i = 0; i < count; ++i) {
            const unsigned char high = static_cast<unsigned char>(bytes[2 + i * 2]);
            const unsigned char low = static_cast<unsigned char>(bytes[3 + i * 2]);
            text[i] = static_cast<wchar_t>((high << 8) | low);
        }
        return text;
    }

    int size = MultiByteToWideChar(
        CP_UTF8, MB_ERR_INVALID_CHARS, bytes.data(), static_cast<int>(bytes.size()), nullptr, 0);
    if (size > 0) {
        std::wstring text(static_cast<size_t>(size), L'\0');
        MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, bytes.data(), static_cast<int>(bytes.size()),
                            text.data(), size);
        return text;
    }

    size = MultiByteToWideChar(
        CP_ACP, 0, bytes.data(), static_cast<int>(bytes.size()), nullptr, 0);
    if (size <= 0) {
        return {};
    }
    std::wstring text(static_cast<size_t>(size), L'\0');
    MultiByteToWideChar(CP_ACP, 0, bytes.data(), static_cast<int>(bytes.size()), text.data(), size);
    return text;
}

} // namespace

namespace LyricsFile {

bool LoadForAudio(const std::wstring& audioPath, Lyrics& lyrics) {
    lyrics = Lyrics{};
    if (audioPath.empty()) {
        return false;
    }

    std::filesystem::path path(audioPath);
    path.replace_extension(L".lrc");
    std::error_code error;
    if (!std::filesystem::exists(path, error)) {
        return false;
    }

    std::ifstream input(path, std::ios::binary);
    if (!input) {
        return false;
    }
    const std::string bytes(
        (std::istreambuf_iterator<char>(input)),
        std::istreambuf_iterator<char>());
    if (bytes.empty()) {
        return false;
    }

    const std::wstring text = DecodeText(bytes);
    if (text.empty()) {
        return false;
    }

    lyrics = ParseLyrics(text);
    return !lyrics.Empty();
}

} // namespace LyricsFile
