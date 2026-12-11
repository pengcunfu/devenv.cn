#pragma once

#include <string>

enum class LogLevel {
    Info = 0,
    Error = 1,
};

// Sets LocalAppData\<appName>\logs\app.log. Call once at process start.
void LogInit(const wchar_t* appName);

void LogWrite(LogLevel level, const std::wstring& text);
void LogLine(const std::wstring& text);
void LogInfo(const std::wstring& text);
void LogError(const std::wstring& text);
