add_library(wximage STATIC
    src/ImageLoader.cpp
)

target_include_directories(wximage PUBLIC include)
wx_set_common(wximage)
target_link_libraries(wximage PUBLIC
    wxcore
    windowscodecs
    ole32
)
