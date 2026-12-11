add_executable(WxImage WIN32
    src/main.cpp
    src/ImageViewerWindow.cpp
    resource/app.rc
)

target_include_directories(WxImage PRIVATE
    src
    resource
    ${CMAKE_SOURCE_DIR}
)
wx_set_common(WxImage)
wx_link_static_runtime(WxImage)

target_link_libraries(WxImage PRIVATE
    wximage
    wxui
    wxcore
    windowscodecs
    msimg32
    ole32
    oleaut32
    shlwapi
    shell32
    comctl32
    gdi32
    user32
    advapi32
)
