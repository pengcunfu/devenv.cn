#pragma once

#include <windows.h>

#include <string>

namespace wxcore {

// Named-mutex single-instance guard. Primary instance holds the mutex until
// destruction; secondary instances forward a path via WM_COPYDATA and activate
// the existing window.
class SingleInstance {
public:
    explicit SingleInstance(const wchar_t* mutexName);
    ~SingleInstance();

    SingleInstance(const SingleInstance&) = delete;
    SingleInstance& operator=(const SingleInstance&) = delete;

    bool IsPrimary() const { return primary_; }

    // Find an existing window and optionally forward a UTF-16 path.
    // windowTitle may be null to match any title for the given class.
    static void ForwardTo(
        const wchar_t* windowClass,
        const wchar_t* windowTitle,
        const std::wstring& path);

    static std::wstring FirstCommandLinePath(const wchar_t* commandLine);

private:
    HANDLE mutex_ = nullptr;
    bool primary_ = false;
};

} // namespace wxcore
