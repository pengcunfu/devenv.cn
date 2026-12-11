#include "netsh_runner.h"

#include "win_util.h"

#include <windows.h>

#include <cstdio>

namespace {

// Build a Windows command line from arguments, quoting each argument that
// contains spaces or quotes (netsh options like `name="X" key=clear` are
// passed as a single argument and need to survive round-trip parsing).
std::wstring BuildCommandLine(const std::vector<std::wstring>& args) {
    std::wstring cmd;
    for (const std::wstring& arg : args) {
        if (!cmd.empty()) cmd += L' ';
        bool need_quote = arg.find_first_of(L" \t\"") != std::wstring::npos;
        if (!need_quote) {
            cmd += arg;
            continue;
        }
        cmd += L'"';
        std::size_t backslashes = 0;
        for (wchar_t c : arg) {
            if (c == L'\\') {
                ++backslashes;
                cmd += c;
            } else if (c == L'"') {
                cmd.append(backslashes * 2 + 1, L'\\');
                cmd += L'"';
                backslashes = 0;
            } else {
                backslashes = 0;
                cmd += c;
            }
        }
        cmd += L'"';
    }
    return cmd;
}

}  // namespace

std::string RunNetsh(const std::vector<std::wstring>& args) {
    HANDLE pipe_read = nullptr;
    HANDLE pipe_write = nullptr;
    SECURITY_ATTRIBUTES sa{};
    sa.nLength = sizeof(sa);
    sa.bInheritHandle = TRUE;
    if (!CreatePipe(&pipe_read, &pipe_write, &sa, 0)) {
        throw std::runtime_error("创建管道失败");
    }
    SetHandleInformation(pipe_read, HANDLE_FLAG_INHERIT, 0);

    STARTUPINFOW si{};
    si.cb = sizeof(si);
    si.dwFlags = STARTF_USESTDHANDLES;
    si.hStdOutput = pipe_write;
    si.hStdError = pipe_write;
    si.wShowWindow = SW_HIDE;

    // argv[0] must be present in the command line; otherwise the first
    // argument (e.g. "wlan") is consumed as the program name by the child.
    std::wstring cmdline = L"\"C:\\Windows\\System32\\netsh.exe\" " + BuildCommandLine(args);
    // Use lpApplicationName = NULL so Windows parses argv[0] from the command
    // line itself and the child receives the arguments as intended.
    PROCESS_INFORMATION pi{};
    BOOL ok = CreateProcessW(
        nullptr,
        cmdline.data(),
        nullptr,
        nullptr,
        TRUE,
        CREATE_NO_WINDOW,
        nullptr,
        nullptr,
        &si,
        &pi);
    CloseHandle(pipe_write);

    if (!ok) {
        CloseHandle(pipe_read);
        throw std::runtime_error("无法启动 netsh");
    }
    CloseHandle(pi.hThread);

    std::vector<char> buffer(4096);
    std::vector<char> data;
    DWORD bytes_read = 0;
    while (ReadFile(pipe_read, buffer.data(), (DWORD)buffer.size(), &bytes_read, nullptr) && bytes_read > 0) {
        data.insert(data.end(), buffer.begin(), buffer.begin() + bytes_read);
    }
    CloseHandle(pipe_read);

    WaitForSingleObject(pi.hProcess, INFINITE);
    DWORD exit_code = 0;
    GetExitCodeProcess(pi.hProcess, &exit_code);
    CloseHandle(pi.hProcess);

    std::string output = winutil::DecodeConsoleBytes(data);
    if (exit_code != 0) {
        std::string message = "netsh 执行失败 (exit code " + std::to_string(exit_code) + ")";
        if (!output.empty()) message += ": " + output.substr(0, 300);
        throw std::runtime_error(message);
    }
    return output;
}
