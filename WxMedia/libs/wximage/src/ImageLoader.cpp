#include "wximage/ImageLoader.h"

#include <wincodec.h>

#include <algorithm>
#include <cwctype>
#include <filesystem>
#include <string>
#include <vector>

#include "wxcore/ComPtr.h"

namespace {

bool HasImageExtension(const std::filesystem::path& path) {
    std::wstring extension = path.extension().wstring();
    std::transform(extension.begin(), extension.end(), extension.begin(),
                   [](wchar_t ch) { return static_cast<wchar_t>(std::towlower(ch)); });
    return extension == L".jpg" || extension == L".jpeg" || extension == L".jfif" ||
           extension == L".png" || extension == L".bmp" || extension == L".gif" ||
           extension == L".tif" || extension == L".tiff" || extension == L".webp" ||
           extension == L".ico";
}

} // namespace

namespace wximage {

bool IsSupportedExtension(const std::wstring& path) {
    return !path.empty() && HasImageExtension(std::filesystem::path(path));
}

bool Decode(const std::wstring& path, int rotationQuarterTurns, DecodedImage& result) {
    result = DecodedImage{};
    if (path.empty()) {
        result.error = L"空路径";
        return false;
    }

    rotationQuarterTurns %= 4;
    if (rotationQuarterTurns < 0) {
        rotationQuarterTurns += 4;
    }

    ComPtr<IWICImagingFactory> factory;
    HRESULT hr = CoCreateInstance(
        CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER,
        IID_PPV_ARGS(factory.GetAddressOf()));
    if (FAILED(hr) || !factory) {
        result.error = L"WIC 初始化失败";
        return false;
    }

    ComPtr<IWICBitmapDecoder> decoder;
    hr = factory->CreateDecoderFromFilename(
        path.c_str(), nullptr, GENERIC_READ, WICDecodeMetadataCacheOnLoad,
        decoder.GetAddressOf());
    if (FAILED(hr) || !decoder) {
        result.error = L"无法解码该格式";
        return false;
    }

    ComPtr<IWICBitmapFrameDecode> frame;
    hr = decoder->GetFrame(0, frame.GetAddressOf());
    if (FAILED(hr) || !frame) {
        result.error = L"无法读取图片帧";
        return false;
    }

    ComPtr<IWICBitmapSource> source;
    if (rotationQuarterTurns == 0) {
        hr = frame->QueryInterface(IID_PPV_ARGS(source.GetAddressOf()));
    } else {
        ComPtr<IWICBitmapFlipRotator> rotator;
        hr = factory->CreateBitmapFlipRotator(rotator.GetAddressOf());
        if (SUCCEEDED(hr) && rotator) {
            WICBitmapTransformOptions transform = WICBitmapTransformRotate90;
            if (rotationQuarterTurns == 2) {
                transform = WICBitmapTransformRotate180;
            } else if (rotationQuarterTurns == 3) {
                transform = WICBitmapTransformRotate270;
            }
            hr = rotator->Initialize(frame.Get(), transform);
            if (SUCCEEDED(hr)) {
                hr = rotator->QueryInterface(IID_PPV_ARGS(source.GetAddressOf()));
            }
        }
    }
    if (FAILED(hr) || !source) {
        result.error = L"图片旋转失败";
        return false;
    }

    ComPtr<IWICFormatConverter> converter;
    hr = factory->CreateFormatConverter(converter.GetAddressOf());
    if (SUCCEEDED(hr) && converter) {
        hr = converter->Initialize(
            source.Get(),
            GUID_WICPixelFormat32bppPBGRA,
            WICBitmapDitherTypeNone,
            nullptr,
            0.0,
            WICBitmapPaletteTypeCustom);
    }
    if (FAILED(hr) || !converter) {
        result.error = L"图片格式转换失败";
        return false;
    }

    UINT width = 0;
    UINT height = 0;
    hr = converter->GetSize(&width, &height);
    if (FAILED(hr) || width == 0 || height == 0) {
        result.error = L"图片尺寸无效";
        return false;
    }

    BITMAPINFO info{};
    info.bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
    info.bmiHeader.biWidth = static_cast<LONG>(width);
    info.bmiHeader.biHeight = -static_cast<LONG>(height);
    info.bmiHeader.biPlanes = 1;
    info.bmiHeader.biBitCount = 32;
    info.bmiHeader.biCompression = BI_RGB;

    void* bits = nullptr;
    HBITMAP bitmap = CreateDIBSection(nullptr, &info, DIB_RGB_COLORS, &bits, nullptr, 0);
    if (!bitmap || !bits) {
        if (bitmap) {
            DeleteObject(bitmap);
        }
        result.error = L"创建图像缓冲区失败";
        return false;
    }

    const UINT stride = width * 4;
    hr = converter->CopyPixels(nullptr, stride, stride * height, static_cast<BYTE*>(bits));
    if (FAILED(hr)) {
        DeleteObject(bitmap);
        result.error = L"复制图像像素失败";
        return false;
    }

    result.bitmap = bitmap;
    result.width = static_cast<int>(width);
    result.height = static_cast<int>(height);
    result.hasAlpha = true;
    result.ok = true;
    return true;
}

std::vector<std::wstring> ScanFolder(const std::wstring& folder) {
    std::vector<std::wstring> files;
    if (folder.empty()) {
        return files;
    }

    std::error_code error;
    std::filesystem::directory_iterator iterator(folder, error);
    if (error) {
        return files;
    }

    for (const auto& entry : iterator) {
        std::error_code entryError;
        if (!entry.is_regular_file(entryError) || entryError) {
            continue;
        }
        if (HasImageExtension(entry.path())) {
            files.push_back(entry.path().wstring());
        }
    }

    std::sort(files.begin(), files.end(), [](const std::wstring& left, const std::wstring& right) {
        const std::wstring leftName = std::filesystem::path(left).filename().wstring();
        const std::wstring rightName = std::filesystem::path(right).filename().wstring();
        return _wcsicmp(leftName.c_str(), rightName.c_str()) < 0;
    });
    return files;
}

} // namespace wximage
