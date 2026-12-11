#pragma once

#include <windows.h>

#include <functional>

#include "wxaudio/PlaylistModel.h"

class PlaylistWindow {
public:
    using IndexCallback = std::function<void(int)>;
    using VoidCallback = std::function<void()>;

    explicit PlaylistWindow(PlaylistModel& playlist);
    ~PlaylistWindow();

    PlaylistWindow(const PlaylistWindow&) = delete;
    PlaylistWindow& operator=(const PlaylistWindow&) = delete;

    void SetCallbacks(IndexCallback play, IndexCallback remove, VoidCallback add, VoidCallback clear);
    bool Create(HINSTANCE instance, HWND owner);
    void Show();
    void Refresh();
    void Destroy();

    HWND Hwnd() const { return window_; }

private:
    static LRESULT CALLBACK WndProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam);
    LRESULT HandleMessage(UINT message, WPARAM wParam, LPARAM lParam);

    void Layout();
    void OnListDoubleClick();
    void OnContextMenu(POINT screenPoint);
    int SelectedIndex() const;
    void RemoveSelected();
    void RevealSelected();

    PlaylistModel& playlist_;
    HWND window_ = nullptr;
    HWND list_ = nullptr;
    HWND addButton_ = nullptr;
    HWND clearButton_ = nullptr;
    HFONT font_ = nullptr;

    IndexCallback playCallback_;
    IndexCallback removeCallback_;
    VoidCallback addCallback_;
    VoidCallback clearCallback_;
};
