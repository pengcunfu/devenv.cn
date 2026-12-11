#pragma once

enum class PlayMode {
    Order = 0,
    Loop = 1,
    Random = 2,
    Single = 3
};

inline const wchar_t* PlayModeName(PlayMode mode) {
    switch (mode) {
    case PlayMode::Order:  return L"顺序";
    case PlayMode::Loop:   return L"循环";
    case PlayMode::Random: return L"随机";
    case PlayMode::Single: return L"单曲";
    }
    return L"顺序";
}

inline PlayMode NextPlayMode(PlayMode mode) {
    switch (mode) {
    case PlayMode::Order:  return PlayMode::Loop;
    case PlayMode::Loop:   return PlayMode::Random;
    case PlayMode::Random: return PlayMode::Single;
    case PlayMode::Single: return PlayMode::Order;
    }
    return PlayMode::Order;
}
