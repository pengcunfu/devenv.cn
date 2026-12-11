#include "wxaudio/PlayerEngine.h"

#include <cmath>
#include <string>
#include <vector>

#include <mfapi.h>
#include <mferror.h>
#include <shlwapi.h>
#include <wininet.h>

#include "wxaudio/Messages.h"
#include "wxcore/Log.h"

PlayerEngine::PlayerEngine() = default;

PlayerEngine::~PlayerEngine() {
    Shutdown();
}

HRESULT STDMETHODCALLTYPE PlayerEngine::Notify::QueryInterface(REFIID riid, void** object) {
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

ULONG STDMETHODCALLTYPE PlayerEngine::Notify::AddRef() {
    return ++refs_;
}

ULONG STDMETHODCALLTYPE PlayerEngine::Notify::Release() {
    const ULONG value = --refs_;
    if (value == 0) {
        delete this;
    }
    return value;
}

HRESULT STDMETHODCALLTYPE PlayerEngine::Notify::EventNotify(DWORD event, DWORD_PTR, DWORD) {
    if (owner_) {
        owner_->OnMediaEvent(event);
    }
    return S_OK;
}

bool PlayerEngine::Initialize(HWND notifyWindow) {
    if (initialized_) {
        return true;
    }
    notifyWindow_ = notifyWindow;
    notify_.Attach(new Notify(this));

    HRESULT hr = CoCreateInstance(
        CLSID_MFMediaEngineClassFactory,
        nullptr,
        CLSCTX_INPROC_SERVER,
        IID_PPV_ARGS(factory_.GetAddressOf()));
    LogLine(L"CoCreateInstance factory hr=" + std::to_wstring(static_cast<long>(hr))
            + L" factory=" + std::to_wstring(factory_.Get() != nullptr));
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

bool PlayerEngine::CreateEngine() {
    if (!factory_) {
        return false;
    }

    ComPtr<IMFAttributes> attributes;
    const HRESULT attributesResult = MFCreateAttributes(attributes.GetAddressOf(), 1);
    LogLine(L"MFCreateAttributes hr=" + std::to_wstring(static_cast<long>(attributesResult)));
    if (FAILED(attributesResult) || !attributes) {
        return false;
    }
    attributes->SetUnknown(MF_MEDIA_ENGINE_CALLBACK, notify_.Get());

    void** vtable = *reinterpret_cast<void***>(factory_.Get());
    if (!vtable) {
        return false;
    }

    // CreateInstance takes flags, attributes and the player pointer; the
    // callback is supplied through the MF_MEDIA_ENGINE_CALLBACK attribute.
    using CreateInstance3Fn = HRESULT(STDMETHODCALLTYPE*)(
        IMFMediaEngineClassFactory*, DWORD, IMFAttributes*, IMFMediaEngine**);
    auto create = reinterpret_cast<CreateInstance3Fn>(vtable[3]);
    const HRESULT hr = create(
        factory_.Get(), 0, attributes.Get(), engine_.GetAddressOf());
    LogLine(L"CreateInstance hr=" + std::to_wstring(static_cast<long>(hr))
            + L" engine=" + std::to_wstring(engine_.Get() != nullptr));
    return SUCCEEDED(hr) && engine_;
}

void PlayerEngine::Shutdown() {
    if (engine_) {
        engine_->Shutdown();
    }
    engine_.Reset();
    notify_.Reset();
    factory_.Reset();
    initialized_ = false;
    playing_ = false;
}

bool PlayerEngine::Open(const std::wstring& source, bool autoPlay) {
    if (!initialized_ || source.empty()) {
        return false;
    }

    std::wstring url = source;
    if (source.rfind(L"http://", 0) != 0 && source.rfind(L"https://", 0) != 0) {
        wchar_t buffer[INTERNET_MAX_URL_LENGTH] = {};
        DWORD length = static_cast<DWORD>(ARRAYSIZE(buffer));
        if (SUCCEEDED(UrlCreateFromPathW(source.c_str(), buffer, &length, 0))) {
            url.assign(buffer, length);
        }
    }

    LogLine(L"Open source=" + url);

    BSTR bstr = SysAllocString(url.c_str());
    if (!bstr) {
        return false;
    }

    playing_ = false;
    stopping_ = false;
    HRESULT hr = engine_->SetSource(bstr);
    LogLine(L"SetSource hr=" + std::to_wstring(static_cast<long>(hr)));
    SysFreeString(bstr);
    if (SUCCEEDED(hr)) {
        hr = engine_->Load();
        LogLine(L"Load hr=" + std::to_wstring(static_cast<long>(hr)));
    }
    if (SUCCEEDED(hr) && autoPlay) {
        hr = engine_->Play();
        LogLine(L"Play hr=" + std::to_wstring(static_cast<long>(hr)));
    }
    if (FAILED(hr)) {
        PostEvent(PlayerEventType::Error, static_cast<LPARAM>(hr));
        return false;
    }
    return true;
}

void PlayerEngine::Play() {
    stopping_ = false;
    if (engine_) {
        engine_->Play();
    }
}

void PlayerEngine::Pause() {
    if (engine_) {
        engine_->Pause();
    }
}

void PlayerEngine::Stop() {
    stopping_ = true;
    if (engine_) {
        engine_->Pause();
        engine_->SetCurrentTime(0.0);
    }
    playing_ = false;
}

void PlayerEngine::SetPositionMs(long long positionMs) {
    if (!engine_) {
        return;
    }
    if (positionMs < 0) {
        positionMs = 0;
    }
    engine_->SetCurrentTime(static_cast<double>(positionMs) / 1000.0);
}

long long PlayerEngine::GetPositionMs() const {
    if (!engine_) {
        return 0;
    }
    const double value = engine_->GetCurrentTime();
    if (!std::isfinite(value) || value < 0.0) {
        return 0;
    }
    return static_cast<long long>(value * 1000.0);
}

long long PlayerEngine::GetDurationMs() const {
    if (!engine_) {
        return 0;
    }
    const double value = engine_->GetDuration();
    if (!std::isfinite(value) || value <= 0.0) {
        return 0;
    }
    return static_cast<long long>(value * 1000.0);
}

void PlayerEngine::SetVolume(int volume) {
    if (volume < 0) {
        volume = 0;
    }
    if (volume > 100) {
        volume = 100;
    }
    volume_ = volume;
    if (engine_) {
        engine_->SetVolume(volume_ / 100.0);
    }
}

void PlayerEngine::SetMuted(bool muted) {
    muted_ = muted;
    if (engine_) {
        engine_->SetMuted(muted_ ? TRUE : FALSE);
    }
}

void PlayerEngine::SetRate(double rate) {
    if (engine_) {
        engine_->SetPlaybackRate(rate);
    }
}

void PlayerEngine::OnMediaEvent(DWORD event) {
    switch (event) {
    case MF_MEDIA_ENGINE_EVENT_PLAYING:
    case MF_MEDIA_ENGINE_EVENT_PAUSE:
    case MF_MEDIA_ENGINE_EVENT_ENDED:
    case MF_MEDIA_ENGINE_EVENT_ERROR:
        LogLine(L"MediaEvent=" + std::to_wstring(event));
        break;
    default:
        break;
    }
    switch (event) {
    case MF_MEDIA_ENGINE_EVENT_LOADEDMETADATA:
        PostEvent(PlayerEventType::LoadedMetadata, static_cast<LPARAM>(GetDurationMs()));
        break;

    case MF_MEDIA_ENGINE_EVENT_CANPLAY:
        PostEvent(PlayerEventType::CanPlay, static_cast<LPARAM>(GetDurationMs()));
        break;

    case MF_MEDIA_ENGINE_EVENT_DURATIONCHANGE:
        PostEvent(PlayerEventType::DurationChanged, static_cast<LPARAM>(GetDurationMs()));
        break;

    case MF_MEDIA_ENGINE_EVENT_PLAYING:
        playing_ = true;
        PostEvent(PlayerEventType::Playing);
        break;

    case MF_MEDIA_ENGINE_EVENT_PAUSE:
        if (stopping_) {
            stopping_ = false;
            break;
        }
        playing_ = false;
        PostEvent(PlayerEventType::Paused);
        break;

    case MF_MEDIA_ENGINE_EVENT_ENDED:
        playing_ = false;
        PostEvent(PlayerEventType::Ended);
        break;

    case MF_MEDIA_ENGINE_EVENT_ERROR: {
        USHORT code = static_cast<USHORT>(0xFFFF);
        IMFMediaError* error = nullptr;
        if (engine_ && SUCCEEDED(engine_->GetError(&error)) && error) {
            code = error->GetErrorCode();
            error->Release();
        }
        PostEvent(PlayerEventType::Error, static_cast<LPARAM>(code));
        break;
    }

    default:
        break;
    }
}

void PlayerEngine::PostEvent(PlayerEventType type, LPARAM data) const {
    if (notifyWindow_) {
        PostMessageW(notifyWindow_, WM_APP_PLAYER_EVENT, static_cast<WPARAM>(type), data);
    }
}
