#include "wifi_scanner.h"

#include "netsh_runner.h"
#include "win_util.h"

#include <algorithm>
#include <cctype>
#include <initializer_list>
#include <optional>
#include <string>
#include <utility>

namespace {

std::string TrimLeft(const std::string& s) {
    std::size_t b = 0;
    while (b < s.size() && std::isspace((unsigned char)s[b])) ++b;
    return s.substr(b);
}

std::string Trim(const std::string& s) {
    std::size_t b = 0;
    std::size_t e = s.size();
    while (b < e && std::isspace((unsigned char)s[b])) ++b;
    while (e > b && std::isspace((unsigned char)s[e - 1])) --e;
    return s.substr(b, e - b);
}

bool StartsWith(const std::string& s, const char* prefix) {
    std::size_t n = std::char_traits<char>::length(prefix);
    return s.size() >= n && s.compare(0, n, prefix) == 0;
}

bool Contains(const std::string& s, const char* needle) {
    return s.find(needle) != std::string::npos;
}

std::string ToLowerAscii(std::string s) {
    for (char& c : s) {
        if (c >= 'A' && c <= 'Z') c += 32;
    }
    return s;
}

std::vector<std::string> SplitLines(const std::string& text) {
    std::vector<std::string> lines;
    std::size_t start = 0;
    while (start <= text.size()) {
        std::size_t end = text.find('\n', start);
        if (end == std::string::npos) end = text.size();
        std::string line = text.substr(start, end - start);
        if (!line.empty() && line.back() == '\r') line.pop_back();
        lines.push_back(std::move(line));
        if (end == text.size()) break;
        start = end + 1;
    }
    return lines;
}

std::optional<std::string> ValueAfterColon(const std::string& line) {
    std::size_t pos = line.find(':');
    if (pos == std::string::npos) return std::nullopt;
    return Trim(line.substr(pos + 1));
}

bool LineHasKey(const std::string& line, std::initializer_list<const char*> keys) {
    std::string trimmed = TrimLeft(line);
    for (const char* key : keys) {
        if (StartsWith(trimmed, key)) return true;
    }
    return false;
}

std::string GetCurrentSsid() {
    try {
        std::string output = RunNetsh({L"wlan", L"show", L"interfaces"});
        bool connected = false;
        std::string ssid;
        for (const std::string& raw : SplitLines(output)) {
            std::string line = TrimLeft(raw);
            if (LineHasKey(line, {"State", "状态"})) {
                std::optional<std::string> value = ValueAfterColon(line);
                if (value && (*value == "connected" || *value == "已连接")) connected = true;
            } else if (LineHasKey(line, {"SSID"})) {
                std::optional<std::string> value = ValueAfterColon(line);
                if (value && !value->empty()) ssid = *value;
            }
        }
        return connected ? ssid : std::string{};
    } catch (...) {
        return {};
    }
}

struct ProfileDetail {
    std::string password;
    bool needs_admin = false;
    bool is_open = false;
};

ProfileDetail ParseProfileDetail(const std::string& name) {
    ProfileDetail detail;
    std::string output;
    try {
        std::wstring wide_name = winutil::Utf8ToWide(name);
        // netsh expects `name=<ssid>` and `key=clear` as separate arguments.
        output = RunNetsh({L"wlan", L"show", L"profile", L"name=" + wide_name, L"key=clear"});
    } catch (const std::exception& e) {
        std::string message = e.what();
        if (Contains(message, "denied") || Contains(message, "拒绝") || Contains(message, "权限")) {
            detail.needs_admin = true;
            detail.password = "需要管理员权限";
        } else {
            detail.password = "无法获取";
        }
        return detail;
    }

    if (Contains(output, "Access is denied") || Contains(output, "访问被拒绝") || Contains(output, "需要管理员权限")) {
        detail.needs_admin = true;
        detail.password = "需要管理员权限";
        return detail;
    }

    for (const std::string& raw : SplitLines(output)) {
        std::string line = TrimLeft(raw);
        if (LineHasKey(line, {"Key Content", "关键内容"})) {
            std::optional<std::string> value = ValueAfterColon(line);
            if (!value) continue;
            std::string val = Trim(*value);
            if (val.empty()) continue;
            std::string lower = ToLowerAscii(val);
            if (lower == "absent" || lower == "none" || val == "无") {
                detail.is_open = true;
            } else {
                detail.password = val;
            }
        } else if (LineHasKey(line, {"Security key", "安全密钥"})) {
            std::optional<std::string> value = ValueAfterColon(line);
            if (!value) continue;
            std::string lower = ToLowerAscii(Trim(*value));
            if (lower == "absent" || lower == "none" || *value == "无") {
                detail.is_open = true;
            }
        } else if (LineHasKey(line, {"Authentication", "身份验证"})) {
            std::optional<std::string> value = ValueAfterColon(line);
            if (value && (Contains(*value, "Open") || Contains(*value, "开放"))) {
                detail.is_open = true;
            }
        }
    }

    if (detail.password.empty()) {
        detail.password = detail.is_open ? "开放网络（无密码）" : "无法获取密码";
    }
    return detail;
}

}  // namespace

std::vector<WifiProfile> ScanWifiProfiles() {
    std::string current_ssid = GetCurrentSsid();
    std::string output = RunNetsh({L"wlan", L"show", L"profiles"});

    std::vector<std::string> names;
    for (const std::string& raw : SplitLines(output)) {
        std::string line = TrimLeft(raw);
        if (!LineHasKey(line, {"All User Profile", "所有用户配置文件"})) continue;
        std::optional<std::string> value = ValueAfterColon(line);
        if (!value) continue;
        std::string name = Trim(*value);
        if (!name.empty() && std::find(names.begin(), names.end(), name) == names.end()) {
            names.push_back(std::move(name));
        }
    }

    std::vector<WifiProfile> profiles;
    profiles.reserve(names.size());
    int index = 1;
    for (const std::string& name : names) {
        WifiProfile profile;
        profile.index = index++;
        profile.name = name;
        if (!current_ssid.empty()) {
            profile.is_current =
                name == current_ssid || name.find(current_ssid) != std::string::npos;
        }
        ProfileDetail detail = ParseProfileDetail(name);
        profile.password = detail.password;
        profile.needs_admin = detail.needs_admin;
        profile.is_open = detail.is_open;
        profiles.push_back(std::move(profile));
    }
    return profiles;
}
