#pragma once

#include <string>
#include <vector>

struct WifiProfile {
    int index = 0;          // 1-based row number
    std::string name;       // UTF-8 SSID
    std::string password;   // UTF-8 password or status text
    bool is_current = false;
    bool needs_admin = false;
    bool is_open = false;
};
