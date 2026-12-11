add_library(wxui STATIC
    src/Theme.cpp
    src/Dpi.cpp
    src/PlaceholderWindow.cpp
)

target_include_directories(wxui PUBLIC include)
wx_set_common(wxui)
target_link_libraries(wxui PUBLIC
    user32
    gdi32
    advapi32
)
