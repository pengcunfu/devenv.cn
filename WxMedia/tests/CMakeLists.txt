add_executable(WxMusicCoreTests
    CoreTests.cpp
)

wx_set_common(WxMusicCoreTests)
wx_link_static_runtime(WxMusicCoreTests)

target_link_libraries(WxMusicCoreTests PRIVATE
    wxaudio
)

add_executable(WxNoteTests
    NoteTests.cpp
)

wx_set_common(WxNoteTests)
wx_link_static_runtime(WxNoteTests)

target_link_libraries(WxNoteTests PRIVATE
    wxnote
)
