#pragma once

#include <windows.h>

#include <atomic>
#include <string>

#include <mfmediaengine.h>

#include "wxcore/ComPtr.h"
#include "wxvideo/Messages.h"

namespace wxvideo {

class VideoEngine {
public:
    VideoEngine();
    ~VideoEngine();

    VideoEngine(const VideoEngine&) = delete;
    VideoEngine& operator=(const VideoEngine&) = delete;

    bool Initialize(HWND notifyWindow, HWND videoWindow);
    void Shutdown();

    bool Open(const std::wstring& path, bool autoPlay);
    void Play();
    void Pause();
    void Stop();
    void TogglePlayPause();

    void SetPositionMs(long long positionMs);
    long long GetPositionMs() const;
    long long GetDurationMs() const;

    void SetVolume(int volume);
    int GetVolume() const { return volume_; }
    void SetMuted(bool muted);
    bool IsMuted() const { return muted_; }

    void SetRate(double rate);
    bool IsPlaying() const { return playing_; }
    bool HasVideo() const;

    void GetNativeSize(DWORD* width, DWORD* height) const;
    void UpdateVideoRect(const RECT& destination);

private:
    class Notify : public IMFMediaEngineNotify {
    public:
        explicit Notify(VideoEngine* owner) : owner_(owner) {}
        virtual ~Notify() = default;

        HRESULT STDMETHODCALLTYPE QueryInterface(REFIID riid, void** object) override;
        ULONG STDMETHODCALLTYPE AddRef() override;
        ULONG STDMETHODCALLTYPE Release() override;
        HRESULT STDMETHODCALLTYPE EventNotify(DWORD event, DWORD_PTR param1, DWORD param2) override;

    private:
        std::atomic<ULONG> refs_{1};
        VideoEngine* owner_ = nullptr;
    };

    friend class Notify;

    bool CreateEngine();
    void OnMediaEvent(DWORD event);
    void PostEvent(VideoEventType type, LPARAM data = 0) const;

    HWND notifyWindow_ = nullptr;
    HWND videoWindow_ = nullptr;
    ComPtr<IMFMediaEngineClassFactory> factory_;
    ComPtr<IMFMediaEngine> engine_;
    ComPtr<IMFMediaEngineEx> engineEx_;
    ComPtr<Notify> notify_;
    int volume_ = 100;
    bool muted_ = false;
    bool playing_ = false;
    bool stopping_ = false;
    bool initialized_ = false;
};

} // namespace wxvideo
