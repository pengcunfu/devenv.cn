add_executable(WxMusic WIN32
    src/main.cpp
    src/MainWindow.cpp
    src/PlaylistWindow.cpp
    src/DesktopLyricsWindow.cpp
    resource/app.rc
)

target_include_directories(WxMusic PRIVATE
    src
    resource
    ${CMAKE_SOURCE_DIR}
)
wx_set_common(WxMusic)
wx_link_static_runtime(WxMusic)

target_link_libraries(WxMusic PRIVATE
    wxaudio
    wxui
    wxcore
    mfplat
    mfuuid
    ole32
    oleaut32
    shlwapi
    shell32
    propsys
    comctl32
    dwmapi
    gdi32
    user32
    advapi32
)
