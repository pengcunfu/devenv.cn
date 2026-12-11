#include "win_util.h"

#include <windows.h>
#include <shellapi.h>

#include <vector>

namespace winutil {

std::wstring Utf8ToWide(const std::string& text) {
    if (text.empty()) return {};
    int size = MultiByteToWideChar(CP_UTF8, 0, text.data(), (int)text.size(), nullptr, 0);
    if (size <= 0) return {};
    std::wstring result(size, L'\0');
    MultiByteToWideChar(CP_UTF8, 0, text.data(), (int)text.size(), result.data(), size);
    return result;
}

std::string WideToUtf8(const std::wstring& text) {
    if (text.empty()) return {};
    int size = WideCharToMultiByte(CP_UTF8, 0, text.data(), (int)text.size(), nullptr, 0, nullptr, nullptr);
    if (size <= 0) return {};
    std::string result(size, '\0');
    WideCharToMultiByte(CP_UTF8, 0, text.data(), (int)text.size(), result.data(), size, nullptr, nullptr);
    return result;
}

static std::string DecodeWithCodePage(UINT cp, const std::vector<char>& data, bool strict) {
    DWORD flags = strict ? MB_ERR_INVALID_CHARS : 0;
    int size = MultiByteToWideChar(cp, flags, data.data(), (int)data.size(), nullptr, 0);
    if (size <= 0) return {};
    std::wstring wide(size, L'\0');
    if (MultiByteToWideChar(cp, flags, data.data(), (int)data.size(), wide.data(), size) <= 0) return {};
    return WideToUtf8(wide);
}

std::string DecodeConsoleBytes(const std::vector<char>& data) {
    if (data.empty()) return {};
    // netsh may already produce UTF-8 on some systems.
    std::string utf8 = DecodeWithCodePage(CP_UTF8, data, /*strict=*/true);
    if (!utf8.empty()) return utf8;
    // Otherwise the output is in the system ANSI (GBK on Chinese Windows) or OEM code page.
    std::string ansi = DecodeWithCodePage(CP_ACP, data, /*strict=*/false);
    if (!ansi.empty()) return ansi;
    return DecodeWithCodePage(CP_OEMCP, data, /*strict=*/false);
}

std::wstring GetExePath() {
    std::vector<wchar_t> buffer(32768);
    DWORD n = GetModuleFileNameW(nullptr, buffer.data(), (DWORD)buffer.size());
    if (n == 0) return {};
    return std::wstring(buffer.data(), n);
}

std::wstring GetExeDirectory() {
    std::wstring path = GetExePath();
    std::size_t pos = path.find_last_of(L"\\/");
    return pos == std::wstring::npos ? L"." : path.substr(0, pos);
}

bool IsElevated() {
    HANDLE token = nullptr;
    if (!OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, &token)) return false;
    TOKEN_ELEVATION elevation{};
    DWORD size = 0;
    BOOL ok = GetTokenInformation(token, TokenElevation, &elevation, sizeof(elevation), &size);
    CloseHandle(token);
    return ok && elevation.TokenIsElevated != 0;
}

bool RelaunchAsAdmin() {
    std::wstring exe = GetExePath();
    if (exe.empty()) return false;
    HINSTANCE result = ShellExecuteW(nullptr, L"runas", exe.c_str(), nullptr, nullptr, SW_SHOWNORMAL);
    return reinterpret_cast<INT_PTR>(result) > 32;
}

}  // namespace winutil
