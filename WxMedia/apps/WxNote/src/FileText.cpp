#include "FileText.h"

#include <windows.h>

#include <algorithm>
#include <filesystem>
#include <new>

namespace {

std::wstring LastErrorText(DWORD code) {
    wchar_t* buffer = nullptr;
    const DWORD length = FormatMessageW(
        FORMAT_MESSAGE_ALLOCATE_BUFFER | FORMAT_MESSAGE_FROM_SYSTEM |
            FORMAT_MESSAGE_IGNORE_INSERTS,
        nullptr,
        code,
        0,
        reinterpret_cast<LPWSTR>(&buffer),
        0,
        nullptr);
    if (length == 0 || !buffer) {
        return L"错误码 " + std::to_wstring(code);
    }
    std::wstring text(buffer, length);
    LocalFree(buffer);
    while (!text.empty() &&
           (text.back() == L'\r' || text.back() == L'\n' || text.back() == L' ')) {
        text.pop_back();
    }
    return text;
}

} // namespace

namespace wxnoteapp {

std::wstring FormatWin32Error(unsigned long code) {
    return LastErrorText(static_cast<DWORD>(code));
}

bool ReadFileBytes(const std::wstring& path, LoadedFile* out) {
    if (!out) {
        return false;
    }
    out->bytes.clear();
    out->readOnly = false;
    out->error.clear();

    const DWORD attributes = GetFileAttributesW(path.c_str());
    if (attributes == INVALID_FILE_ATTRIBUTES) {
        out->error = L"无法读取文件：" + LastErrorText(GetLastError());
        return false;
    }
    if ((attributes & FILE_ATTRIBUTE_DIRECTORY) != 0) {
        out->error = L"目标是一个文件夹，不是文件。";
        return false;
    }
    out->readOnly = (attributes & FILE_ATTRIBUTE_READONLY) != 0;

    HANDLE file = CreateFileW(
        path.c_str(),
        GENERIC_READ,
        FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
        nullptr,
        OPEN_EXISTING,
        FILE_ATTRIBUTE_NORMAL,
        nullptr);
    if (file == INVALID_HANDLE_VALUE) {
        out->error = L"无法打开文件：" + LastErrorText(GetLastError());
        return false;
    }

    LARGE_INTEGER size{};
    if (!GetFileSizeEx(file, &size)) {
        out->error = L"无法获取文件大小：" + LastErrorText(GetLastError());
        CloseHandle(file);
        return false;
    }
    if (size.QuadPart < 0 || static_cast<uint64_t>(size.QuadPart) > kMaxTextFileBytes) {
        out->error = L"文件过大（超过 64 MB），暂不支持打开。";
        CloseHandle(file);
        return false;
    }

    try {
        out->bytes.resize(static_cast<size_t>(size.QuadPart));
    } catch (const std::bad_alloc&) {
        out->error = L"内存不足，无法打开该文件。";
        CloseHandle(file);
        return false;
    }

    size_t offset = 0;
    while (offset < out->bytes.size()) {
        const DWORD remaining = static_cast<DWORD>(out->bytes.size() - offset);
        const DWORD chunk = std::min<DWORD>(remaining, 1024u * 1024u);
        DWORD read = 0;
        if (!ReadFile(file, out->bytes.data() + offset, chunk, &read, nullptr) || read == 0) {
            out->error = L"读取文件失败：" + LastErrorText(GetLastError());
            CloseHandle(file);
            out->bytes.clear();
            return false;
        }
        offset += read;
    }

    CloseHandle(file);
    return true;
}

bool WriteFileBytes(const std::wstring& path, const std::vector<uint8_t>& bytes, std::wstring* error) {
    if (error) {
        error->clear();
    }
    HANDLE file = CreateFileW(
        path.c_str(),
        GENERIC_WRITE,
        FILE_SHARE_READ,
        nullptr,
        CREATE_ALWAYS,
        FILE_ATTRIBUTE_NORMAL,
        nullptr);
    if (file == INVALID_HANDLE_VALUE) {
        if (error) {
            *error = L"无法写入文件：" + LastErrorText(GetLastError());
        }
        return false;
    }

    size_t offset = 0;
    while (offset < bytes.size()) {
        const DWORD remaining = static_cast<DWORD>(bytes.size() - offset);
        const DWORD chunk = std::min<DWORD>(remaining, 1024u * 1024u);
        DWORD written = 0;
        if (!WriteFile(file, bytes.data() + offset, chunk, &written, nullptr) || written == 0) {
            if (error) {
                *error = L"写入文件失败：" + LastErrorText(GetLastError());
            }
            CloseHandle(file);
            return false;
        }
        offset += written;
    }

    CloseHandle(file);
    return true;
}

std::wstring FullPath(const std::wstring& path) {
    if (path.empty()) {
        return {};
    }
    const DWORD needed = GetFullPathNameW(path.c_str(), 0, nullptr, nullptr);
    if (needed == 0) {
        return path;
    }
    std::wstring full(static_cast<size_t>(needed), L'\0');
    const DWORD written = GetFullPathNameW(path.c_str(), needed, full.data(), nullptr);
    if (written == 0 || written >= needed) {
        return path;
    }
    full.resize(static_cast<size_t>(written));
    return full;
}

std::wstring FileName(const std::wstring& path) {
    if (path.empty()) {
        return {};
    }
    const std::wstring name = std::filesystem::path(path).filename().wstring();
    return name.empty() ? path : name;
}

} // namespace wxnoteapp
