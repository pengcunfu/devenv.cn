#pragma once

#include <windows.h>

#include <atomic>
#include <string>

#include <mfmediaengine.h>

#include "wxaudio/Messages.h"
#include "wxcore/ComPtr.h"

class PlayerEngine {
public:
    PlayerEngine();
    ~PlayerEngine();

    PlayerEngine(const PlayerEngine&) = delete;
    PlayerEngine& operator=(const PlayerEngine&) = delete;

    bool Initialize(HWND notifyWindow);
    void Shutdown();

    bool Open(const std::wstring& source, bool autoPlay);
    void Play();
    void Pause();
    void Stop();

    void SetPositionMs(long long positionMs);
    long long GetPositionMs() const;
    long long GetDurationMs() const;

    void SetVolume(int volume);
    int GetVolume() const { return volume_; }
    void SetMuted(bool muted);
    bool IsMuted() const { return muted_; }

    void SetRate(double rate);
    bool IsPlaying() const { return playing_; }

private:
    class Notify : public IMFMediaEngineNotify {
    public:
        explicit Notify(PlayerEngine* owner) : owner_(owner) {}
        virtual ~Notify() = default;

        HRESULT STDMETHODCALLTYPE QueryInterface(REFIID riid, void** object) override;
        ULONG STDMETHODCALLTYPE AddRef() override;
        ULONG STDMETHODCALLTYPE Release() override;
        HRESULT STDMETHODCALLTYPE EventNotify(DWORD event, DWORD_PTR param1, DWORD param2) override;

    private:
        std::atomic<ULONG> refs_{1};
        PlayerEngine* owner_ = nullptr;
    };

    friend class Notify;

    void OnMediaEvent(DWORD event);
    void PostEvent(PlayerEventType type, LPARAM data = 0) const;
    bool CreateEngine();

    HWND notifyWindow_ = nullptr;
    ComPtr<IMFMediaEngineClassFactory> factory_;
    ComPtr<IMFMediaEngine> engine_;
    ComPtr<Notify> notify_;
    int volume_ = 100;
    bool muted_ = false;
    bool playing_ = false;
    bool stopping_ = false;
    bool initialized_ = false;
};
