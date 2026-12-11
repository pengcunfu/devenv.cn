#pragma once

#include <windows.h>

#include <string>
#include <vector>

namespace wximage {

struct DecodedImage {
    HBITMAP bitmap = nullptr;
    int width = 0;
    int height = 0;
    bool hasAlpha = false;
    bool ok = false;
    std::wstring error;
};

bool Decode(const std::wstring& path, int rotationQuarterTurns, DecodedImage& result);
bool IsSupportedExtension(const std::wstring& path);
std::vector<std::wstring> ScanFolder(const std::wstring& folder);

} // namespace wximage
