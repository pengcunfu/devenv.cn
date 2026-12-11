#pragma once

#include "wifi_types.h"

#include <stdexcept>
#include <vector>

// Scans saved WiFi profiles and their passwords via netsh.
// Throws std::runtime_error with a UTF-8 message on failure.
std::vector<WifiProfile> ScanWifiProfiles();
