add_library(wxcore STATIC
    src/Utf.cpp
    src/Log.cpp
    src/CoverLoader.cpp
    src/FileAssociation.cpp
    src/SingleInstance.cpp
    src/WindowPlacement.cpp
)

target_include_directories(wxcore PUBLIC include)
wx_set_common(wxcore)
target_link_libraries(wxcore PUBLIC
    ole32
    shell32
    shlwapi
    advapi32
    user32
    gdi32
)
