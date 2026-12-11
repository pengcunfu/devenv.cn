add_executable(WxVideo WIN32
    src/main.cpp
    src/VideoPlayerWindow.cpp
    resource/app.rc
)

target_include_directories(WxVideo PRIVATE
    src
    resource
    ${CMAKE_SOURCE_DIR}
)
wx_set_common(WxVideo)
wx_link_static_runtime(WxVideo)

target_link_libraries(WxVideo PRIVATE
    wxvideo
    wxui
    wxcore
    mfplat
    mfuuid
    ole32
    oleaut32
    shlwapi
    shell32
    comctl32
    comdlg32
    gdi32
    user32
    advapi32
)
