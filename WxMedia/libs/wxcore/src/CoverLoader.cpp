#include "wxcore/CoverLoader.h"

#include <shobjidl.h>
#include <shlwapi.h>

#include <filesystem>

#include "wxcore/ComPtr.h"

namespace {

HBITMAP LoadThumbnail(const std::wstring& path, int size) {
    ComPtr<IShellItem> item;
    if (FAILED(SHCreateItemFromParsingName(
            path.c_str(), nullptr, IID_PPV_ARGS(item.GetAddressOf()))) ||
        !item) {
        return nullptr;
    }

    ComPtr<IShellItemImageFactory> factory;
    if (FAILED(item->QueryInterface(IID_PPV_ARGS(factory.GetAddressOf()))) || !factory) {
        return nullptr;
    }

    SIZE requested{size, size};
    HBITMAP bitmap = nullptr;
    HRESULT hr = factory->GetImage(
        requested, SIIGBF_THUMBNAILONLY | SIIGBF_BIGGERSIZEOK, &bitmap);
    if (FAILED(hr) || !bitmap) {
        hr = factory->GetImage(
            requested, SIIGBF_THUMBNAILONLY | SIIGBF_RESIZETOFIT, &bitmap);
    }
    return SUCCEEDED(hr) ? bitmap : nullptr;
}

} // namespace

namespace CoverLoader {

HBITMAP Load(const std::wstring& audioPath, int size) {
    if (audioPath.empty() || size <= 0) {
        return nullptr;
    }

    std::error_code absoluteError;
    std::filesystem::path audio = std::filesystem::absolute(audioPath, absoluteError);
    if (absoluteError) {
        audio = audioPath;
    }

    HBITMAP bitmap = LoadThumbnail(audio.wstring(), size);
    if (bitmap) {
        return bitmap;
    }

    // Many albums keep artwork beside the audio file instead of embedding it.
    const std::filesystem::path folder = audio.parent_path();
    const wchar_t* names[] = {
        L"cover.jpg", L"folder.jpg", L"front.jpg", L"cover.jpeg", L"folder.jpeg",
        L"cover.png", L"folder.png"};
    for (const wchar_t* name : names) {
        std::error_code error;
        const std::filesystem::path candidate = folder / name;
        if (!std::filesystem::exists(candidate, error)) {
            continue;
        }
        bitmap = LoadThumbnail(candidate.wstring(), size);
        if (bitmap) {
            return bitmap;
        }
    }
    return nullptr;
}

} // namespace CoverLoader
