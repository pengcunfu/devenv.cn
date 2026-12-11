#include "wxaudio/ShellMetadata.h"

#include <windows.h>

#include <wtypes.h>
#include <propsys.h>
#include <propkey.h>
#include <propvarutil.h>
#include <shobjidl.h>
#include <shlwapi.h>

namespace {

std::wstring ReadString(IPropertyStore* store, REFPROPERTYKEY key) {
    PROPVARIANT value;
    PropVariantInit(&value);
    std::wstring result;
    if (SUCCEEDED(store->GetValue(key, &value))) {
        PWSTR text = nullptr;
        if (SUCCEEDED(PropVariantToStringAlloc(value, &text)) && text) {
            result = text;
            CoTaskMemFree(text);
        }
    }
    PropVariantClear(&value);
    return result;
}

long long ReadDuration(IPropertyStore* store) {
    PROPVARIANT value;
    PropVariantInit(&value);
    unsigned long long ticks = 0;
    if (SUCCEEDED(store->GetValue(PKEY_Media_Duration, &value)) &&
        SUCCEEDED(PropVariantToUInt64(value, &ticks))) {
        PropVariantClear(&value);
        return static_cast<long long>(ticks / 10000ULL);
    }
    PropVariantClear(&value);
    return 0;
}

} // namespace

namespace ShellMetadata {

bool Read(const std::wstring& path, Track& track) {
    IPropertyStore* store = nullptr;
    const HRESULT hr = SHGetPropertyStoreFromParsingName(
        path.c_str(),
        nullptr,
        GPS_DEFAULT,
        IID_PPV_ARGS(&store));
    if (FAILED(hr) || !store) {
        return false;
    }

    track.title = ReadString(store, PKEY_Title);
    track.artist = ReadString(store, PKEY_Music_Artist);
    track.album = ReadString(store, PKEY_Music_AlbumTitle);
    track.durationMs = ReadDuration(store);

    store->Release();
    return true;
}

} // namespace ShellMetadata
