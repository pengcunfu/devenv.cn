add_library(wxaudio STATIC
    src/PlaylistModel.cpp
    src/LyricsParser.cpp
    src/PlayerEngine.cpp
    src/Settings.cpp
    src/PlaylistStore.cpp
    src/ShellMetadata.cpp
    src/LyricsFile.cpp
)

target_include_directories(wxaudio PUBLIC include)
wx_set_common(wxaudio)
target_link_libraries(wxaudio PUBLIC wxcore)
target_link_libraries(wxaudio PRIVATE
    mfplat
    mfuuid
    ole32
    oleaut32
    shlwapi
    shell32
    propsys
    advapi32
    user32
)
