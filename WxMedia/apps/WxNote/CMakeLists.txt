add_executable(WxNote WIN32
    src/main.cpp
    src/NoteWindow.cpp
    src/NoteDialogs.cpp
    src/NoteSettings.cpp
    src/FileText.cpp
    resource/app.rc
)

target_include_directories(WxNote PRIVATE
    src
    resource
    ${CMAKE_SOURCE_DIR}
)
wx_set_common(WxNote)
wx_link_static_runtime(WxNote)

target_link_libraries(WxNote PRIVATE
    wxnote
    wxui
    wxcore
    comdlg32
    ole32
    oleaut32
    shlwapi
    shell32
    comctl32
    gdi32
    user32
    advapi32
)
