#pragma once

#include <windows.h>

#include <string>

namespace CoverLoader {
HBITMAP Load(const std::wstring& audioPath, int size);
}
