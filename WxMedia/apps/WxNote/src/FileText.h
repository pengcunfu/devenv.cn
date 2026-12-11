#pragma once

#include <cstdint>
#include <string>
#include <vector>

namespace wxnoteapp {

constexpr size_t kMaxTextFileBytes = 64u * 1024u * 1024u;

struct LoadedFile {
    std::vector<uint8_t> bytes;
    bool readOnly = false;
    std::wstring error;
};

bool ReadFileBytes(const std::wstring& path, LoadedFile* out);
bool WriteFileBytes(const std::wstring& path, const std::vector<uint8_t>& bytes, std::wstring* error);

std::wstring FormatWin32Error(unsigned long code);
std::wstring FullPath(const std::wstring& path);
std::wstring FileName(const std::wstring& path);

} // namespace wxnoteapp
