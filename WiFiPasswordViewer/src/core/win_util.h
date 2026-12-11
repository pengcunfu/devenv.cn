#pragma once

#include <string>
#include <vector>

namespace winutil {

std::wstring Utf8ToWide(const std::string& text);
std::string WideToUtf8(const std::wstring& text);

// Decode bytes captured from a console process (netsh):
// tries UTF-8 first, then the system ANSI and OEM code pages.
std::string DecodeConsoleBytes(const std::vector<char>& data);

std::wstring GetExePath();
std::wstring GetExeDirectory();

bool IsElevated();
bool RelaunchAsAdmin();

}  // namespace winutil
