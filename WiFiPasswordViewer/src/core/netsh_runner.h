#pragma once

#include <stdexcept>
#include <string>
#include <vector>

// Runs netsh with the given arguments (wide strings) and returns the decoded
// UTF-8 output. Throws std::runtime_error with a UTF-8 message on failure.
std::string RunNetsh(const std::vector<std::wstring>& args);
