add_library(wxnote STATIC
    src/TextFile.cpp
)

target_include_directories(wxnote PUBLIC include)
wx_set_common(wxnote)

target_link_libraries(wxnote PUBLIC
    kernel32
)
