#include <cassert>
#include <iostream>

#include "wxaudio/Lyrics.h"
#include "wxaudio/LyricsParser.h"
#include "wxaudio/PlaylistModel.h"

namespace {

Track MakeTrack(const wchar_t* name) {
    Track track;
    track.source = name;
    track.title = name;
    return track;
}

PlaylistModel MakePlaylist(int count) {
    PlaylistModel playlist;
    for (int i = 0; i < count; ++i) {
        playlist.Append(MakeTrack(i == 0 ? L"a" : (i == 1 ? L"b" : L"c")));
    }
    return playlist;
}

void TestOrder() {
    PlaylistModel playlist = MakePlaylist(3);
    assert(playlist.CurrentIndex() == 0);
    assert(playlist.NextIndex(true) == 1);
    playlist.SetCurrent(2);
    assert(playlist.NextIndex(true) == -1);
    assert(playlist.PrevIndex() == 1);
}

void TestLoop() {
    PlaylistModel playlist = MakePlaylist(3);
    playlist.SetMode(PlayMode::Loop);
    playlist.SetCurrent(2);
    assert(playlist.NextIndex(true) == 0);
    assert(playlist.PrevIndex() == 1);
}

void TestSingle() {
    PlaylistModel playlist = MakePlaylist(3);
    playlist.SetMode(PlayMode::Single);
    playlist.SetCurrent(1);
    assert(playlist.NextIndex(true) == 1);
    assert(playlist.PrevIndex() == 1);
}

void TestRandom() {
    PlaylistModel playlist = MakePlaylist(3);
    playlist.SetMode(PlayMode::Random);
    playlist.SetCurrent(1);
    for (int i = 0; i < 100; ++i) {
        const int next = playlist.NextIndex(true);
        assert(next >= 0 && next < 3);
        assert(next != 1);
    }
    assert(playlist.PrevIndex() >= 0);
}

void TestRemoveCurrent() {
    PlaylistModel playlist = MakePlaylist(3);
    playlist.SetCurrent(1);
    playlist.Remove(1);
    assert(playlist.Size() == 2);
    assert(playlist.CurrentIndex() == 1);
    playlist.Remove(1);
    assert(playlist.CurrentIndex() == 0);
    playlist.Remove(0);
    assert(playlist.Empty());
    assert(playlist.CurrentIndex() == -1);
}

void TestInsertBeforeCurrent() {
    PlaylistModel playlist = MakePlaylist(2);
    playlist.SetCurrent(1);
    playlist.Insert(0, MakeTrack(L"x"));
    assert(playlist.Size() == 3);
    assert(playlist.CurrentIndex() == 2);
}

void TestLyrics() {
    const Lyrics lyrics = ParseLyrics(
        L"[00:01.00]first\n"
        L"[00:02.50][00:03.50]second\n"
        L"\n"
        L"[offset:100]\n");
    assert(lyrics.lines.size() == 3);
    assert(lyrics.lines[0].timestampMs == 900);
    assert(lyrics.lines[0].text == L"first");
    assert(lyrics.lines[1].timestampMs == 2400);
    assert(lyrics.lines[1].text == L"second");
    assert(lyrics.lines[2].timestampMs == 3400);

    assert(FindLyricIndex(lyrics, 0) == -1);
    assert(FindLyricIndex(lyrics, 900) == 0);
    assert(FindLyricIndex(lyrics, 2500) == 1);
    assert(FindLyricIndex(lyrics, 5000) == 2);
}

} // namespace

int main() {
    TestOrder();
    TestLoop();
    TestSingle();
    TestRandom();
    TestRemoveCurrent();
    TestInsertBeforeCurrent();
    TestLyrics();
    std::cout << "Core tests passed\n";
    return 0;
}
