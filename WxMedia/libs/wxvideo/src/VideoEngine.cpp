#include "wxvideo/VideoEngine.h"

#include <cmath>
#include <string>

#include <mfapi.h>
#include <mferror.h>
#include <shlwapi.h>
#include <wininet.h>

#include "wxcore/Log.h"

namespace wxvideo {

VideoEngine::VideoEngine() = default;

VideoEngine::~VideoEngine() {
    Shutdown();
}

HRESULT STDMETHODCALLTYPE VideoEngine::Notify::QueryInterface(REFIID riid, void** object) {
    if (!object) {
        return E_POINTER;
    }
    *object = nullptr;
    if (IsEqualIID(riid, IID_IUnknown) || IsEqualIID(riid, IID_IMFMediaEngineNotify)) {
        *object = static_cast<IMFMediaEngineNotify*>(this);
        AddRef();
        return S_OK;
    }
    return E_NOINTERFACE;
}

ULONG STDMETHODCALLTYPE VideoEngine::Notify::AddRef() {
    return ++refs_;
}

ULONG STDMETHODCALLTYPE VideoEngine::Notify::Release() {
    const ULONG value = --refs_;
    if (value == 0) {
        delete this;
    }
    return value;
}

HRESULT STDMETHODCALLTYPE VideoEngine::Notify::EventNotify(DWORD event, DWORD_PTR, DWORD) {
    if (owner_) {
        owner_->OnMediaEvent(event);
    }
    return S_OK;
}

bool VideoEngine::Initialize(HWND notifyWindow, HWND videoWindow) {
    if (initialized_) {
        return true;
    }
    if (!notifyWindow || !videoWindow) {
        return false;
    }
    notifyWindow_ = notifyWindow;
    videoWindow_ = videoWindow;
    notify_.Attach(new Notify(this));

    HRESULT hr = CoCreateInstance(
        CLSID_MFMediaEngineClassFactory,
        nullptr,
        CLSCTX_INPROC_SERVER,
        IID_PPV_ARGS(factory_.GetAddressOf()));
    LogInfo(L"VideoEngine factory hr=" + std::to_wstring(static_cast<long>(hr)));
    if (FAILED(hr) || !factory_) {
        return false;
    }
    if (!CreateEngine()) {
        return false;
    }

    engine_->SetVolume(volume_ / 100.0);
    engine_->SetMuted(muted_ ? TRUE : FALSE);
    initialized_ = true;
    return true;
}

bool VideoEngine::CreateEngine() {
    if (!factory_ || !videoWindow_) {
        return false;
    }

    ComPtr<IMFAttributes> attributes;
    if (FAILED(MFCreateAttributes(attributes.GetAddressOf(), 3)) || !attributes) {
        return false;
    }
    attributes->SetUnknown(MF_MEDIA_ENGINE_CALLBACK, notify_.Get());
    attributes->SetUINT64(MF_MEDIA_ENGINE_PLAYBACK_HWND, reinterpret_cast<UINT64>(videoWindow_));

    void** vtable = *reinterpret_cast<void***>(factory_.Get());
    if (!vtable) {
        return false;
    }
    using CreateInstance3Fn = HRESULT(STDMETHODCALLTYPE*)(
        IMFMediaEngineClassFactory*, DWORD, IMFAttributes*, IMFMediaEngine**);
    auto create = reinterpret_cast<CreateInstance3Fn>(vtable[3]);
    const HRESULT hr = create(factory_.Get(), 0, attributes.Get(), engine_.GetAddressOf());
    LogInfo(L"VideoEngine CreateInstance hr=" + std::to_wstring(static_cast<long>(hr)));
    if (FAILED(hr) || !engine_) {
        return false;
    }

    engineEx_.Reset();
    engine_->QueryInterface(IID_PPV_ARGS(engineEx_.GetAddressOf()));
    return true;
}

void VideoEngine::Shutdown() {
    if (engine_) {
        engine_->Shutdown();
    }
    engineEx_.Reset();
    engine_.Reset();
    notify_.Reset();
    factory_.Reset();
    initialized_ = false;
    playing_ = false;
}

bool VideoEngine::Open(const std::wstring& path, bool autoPlay) {
    if (!initialized_ || path.empty()) {
        return false;
    }

    std::wstring url = path;
    if (path.rfind(L"http://", 0) != 0 && path.rfind(L"https://", 0) != 0) {
        if (GetFileAttributesW(path.c_str()) == INVALID_FILE_ATTRIBUTES) {
            PostEvent(VideoEventType::Error, static_cast<LPARAM>(MF_MEDIA_ENGINE_ERR_SRC_NOT_SUPPORTED));
            return false;
        }
        wchar_t buffer[INTERNET_MAX_URL_LENGTH] = {};
        DWORD length = static_cast<DWORD>(ARRAYSIZE(buffer));
        if (SUCCEEDED(UrlCreateFromPathW(path.c_str(), buffer, &length, 0))) {
            url.assign(buffer, length);
        }
    }

    BSTR bstr = SysAllocString(url.c_str());
    if (!bstr) {
        return false;
    }

    playing_ = false;
    stopping_ = false;
    HRESULT hr = engine_->SetSource(bstr);
    SysFreeString(bstr);
    if (SUCCEEDED(hr)) {
        hr = engine_->Load();
    }
    if (SUCCEEDED(hr) && autoPlay) {
        hr = engine_->Play();
    }
    if (FAILED(hr)) {
        PostEvent(VideoEventType::Error, static_cast<LPARAM>(hr));
        return false;
    }
    return true;
}

void VideoEngine::Play() {
    stopping_ = false;
    if (engine_) {
        engine_->Play();
    }
}

void VideoEngine::Pause() {
    if (engine_) {
        engine_->Pause();
    }
}

void VideoEngine::Stop() {
    stopping_ = true;
    if (engine_) {
        engine_->Pause();
        engine_->SetCurrentTime(0.0);
    }
    playing_ = false;
}

void VideoEngine::TogglePlayPause() {
    if (playing_) {
        Pause();
    } else {
        Play();
    }
}

void VideoEngine::SetPositionMs(long long positionMs) {
    if (!engine_) {
        return;
    }
    if (positionMs < 0) {
        positionMs = 0;
    }
    engine_->SetCurrentTime(static_cast<double>(positionMs) / 1000.0);
}

long long VideoEngine::GetPositionMs() const {
    if (!engine_) {
        return 0;
    }
    const double value = engine_->GetCurrentTime();
    if (!std::isfinite(value) || value < 0.0) {
        return 0;
    }
    return static_cast<long long>(value * 1000.0);
}

long long VideoEngine::GetDurationMs() const {
    if (!engine_) {
        return 0;
    }
    const double value = engine_->GetDuration();
    if (!std::isfinite(value) || value <= 0.0) {
        return 0;
    }
    return static_cast<long long>(value * 1000.0);
}

void VideoEngine::SetVolume(int volume) {
    volume_ = volume < 0 ? 0 : (volume > 100 ? 100 : volume);
    if (engine_) {
        engine_->SetVolume(volume_ / 100.0);
    }
}

void VideoEngine::SetMuted(bool muted) {
    muted_ = muted;
    if (engine_) {
        engine_->SetMuted(muted_ ? TRUE : FALSE);
    }
}

void VideoEngine::SetRate(double rate) {
    if (engine_) {
        engine_->SetPlaybackRate(rate);
    }
}

bool VideoEngine::HasVideo() const {
    return engine_ && engine_->HasVideo();
}

void VideoEngine::GetNativeSize(DWORD* width, DWORD* height) const {
    if (width) {
        *width = 0;
    }
    if (height) {
        *height = 0;
    }
    if (!engine_ || !width || !height) {
        return;
    }
    DWORD w = 0;
    DWORD h = 0;
    if (SUCCEEDED(engine_->GetNativeVideoSize(&w, &h))) {
        *width = w;
        *height = h;
    }
}

void VideoEngine::UpdateVideoRect(const RECT& destination) {
    if (!engineEx_) {
        return;
    }
    engineEx_->UpdateVideoStream(nullptr, &destination, nullptr);
}

void VideoEngine::OnMediaEvent(DWORD event) {
    switch (event) {
    case MF_MEDIA_ENGINE_EVENT_LOADEDMETADATA:
        PostEvent(VideoEventType::LoadedMetadata, static_cast<LPARAM>(GetDurationMs()));
        break;
    case MF_MEDIA_ENGINE_EVENT_CANPLAY:
        PostEvent(VideoEventType::CanPlay, static_cast<LPARAM>(GetDurationMs()));
        break;
    case MF_MEDIA_ENGINE_EVENT_DURATIONCHANGE:
        PostEvent(VideoEventType::DurationChanged, static_cast<LPARAM>(GetDurationMs()));
        break;
    case MF_MEDIA_ENGINE_EVENT_PLAYING:
        playing_ = true;
        PostEvent(VideoEventType::Playing);
        break;
    case MF_MEDIA_ENGINE_EVENT_PAUSE:
        if (stopping_) {
            stopping_ = false;
            break;
        }
        playing_ = false;
        PostEvent(VideoEventType::Paused);
        break;
    case MF_MEDIA_ENGINE_EVENT_ENDED:
        playing_ = false;
        PostEvent(VideoEventType::Ended);
        break;
    case MF_MEDIA_ENGINE_EVENT_ERROR: {
        USHORT code = static_cast<USHORT>(0xFFFF);
        IMFMediaError* error = nullptr;
        if (engine_ && SUCCEEDED(engine_->GetError(&error)) && error) {
            code = error->GetErrorCode();
            error->Release();
        }
        PostEvent(VideoEventType::Error, static_cast<LPARAM>(code));
        break;
    }
    default:
        break;
    }
}

void VideoEngine::PostEvent(VideoEventType type, LPARAM data) const {
    if (notifyWindow_) {
        PostMessageW(notifyWindow_, wxvideo::WM_APP_VIDEO_EVENT, static_cast<WPARAM>(type), data);
    }
}

} // namespace wxvideo
