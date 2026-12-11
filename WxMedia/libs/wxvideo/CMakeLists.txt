add_library(wxvideo STATIC
    src/Status.cpp
    src/VideoEngine.cpp
)

target_include_directories(wxvideo PUBLIC include)
wx_set_common(wxvideo)
target_link_libraries(wxvideo PUBLIC wxcore)
target_link_libraries(wxvideo PRIVATE
    mfplat
    mfuuid
    ole32
    oleaut32
    shlwapi
    user32
)
