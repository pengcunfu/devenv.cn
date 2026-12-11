<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { ElMessage } from 'element-plus'
import { rpc } from '@/bridge/rpc'
import type { MediaUrlItem } from '@/bridge/contracts'

type PlayMode = 'order' | 'loop' | 'random' | 'single'

interface Track {
  path: string
  name: string
  sizeText: string
  url: string
}

interface LyricLine {
  time: number
  text: string
}

const AUDIO_FILTER =
  '音频文件|*.mp3;*.flac;*.wav;*.m4a;*.aac;*.ogg;*.opus;*.wma;*.ape|所有文件|*.*'

const tracks = ref<Track[]>([])
const index = ref(-1)
const playing = ref(false)
const position = ref(0)
const duration = ref(0)
const volume = ref(80)
const mode = ref<PlayMode>('order')
const lyrics = ref<LyricLine[]>([])
const currentLyric = ref('')
const loading = ref(false)
const status = ref('把音乐文件拖进主窗口，或点击“打开文件”')
const audioRef = ref<HTMLAudioElement | null>(null)

const current = computed(() => (index.value >= 0 ? tracks.value[index.value] : null))
const progressMax = computed(() => (duration.value > 0 ? duration.value : 1))

const modeLabels: Record<PlayMode, string> = {
  order: '顺序',
  loop: '循环',
  random: '随机',
  single: '单曲',
}

function formatTime(seconds: number) {
  if (!Number.isFinite(seconds) || seconds < 0) seconds = 0
  const total = Math.floor(seconds)
  return `${String(Math.floor(total / 60)).padStart(2, '0')}:${String(total % 60).padStart(2, '0')}`
}

function savePlaylist() {
  try {
    localStorage.setItem(
      'wx-music-playlist',
      JSON.stringify({ paths: tracks.value.map((track) => track.path), mode: mode.value, volume: volume.value }),
    )
  } catch {
    // 私密模式下忽略
  }
}

function loadPlaylistSettings() {
  try {
    const raw = localStorage.getItem('wx-music-playlist')
    if (!raw) return { paths: [] as string[] }
    const parsed = JSON.parse(raw) as { paths?: string[]; mode?: PlayMode; volume?: number }
    if (parsed.mode && parsed.mode in modeLabels) mode.value = parsed.mode
    if (typeof parsed.volume === 'number') volume.value = Math.min(100, Math.max(0, parsed.volume))
    return { paths: parsed.paths ?? [] }
  } catch {
    return { paths: [] as string[] }
  }
}

async function resolvePaths(paths: string[], replace: boolean, autoPlay = true) {
  if (paths.length === 0) return
  if (replace) {
    stopPlayback()
    tracks.value = []
    index.value = -1
  }
  loading.value = true
  try {
    const result = await rpc.invoke('media.urls', { paths })
    const added = result.items.map((item: MediaUrlItem) => ({
      path: item.path,
      name: item.name,
      sizeText: item.sizeText,
      url: item.url,
    }))
    tracks.value = [...tracks.value, ...added]
    savePlaylist()
    if (added.length > 0) {
      if (autoPlay) await playIndex(replace ? 0 : tracks.value.length - added.length)
      else index.value = 0
    }
  } catch (exception) {
    ElMessage.error(exception instanceof Error ? exception.message : String(exception))
  } finally {
    loading.value = false
  }
}

function clearPlaylist() {
  stopPlayback()
  tracks.value = []
  index.value = -1
  lyrics.value = []
  currentLyric.value = ''
  savePlaylist()
}

async function openFiles() {
  const picked = await rpc.invoke('dialog.pickFiles', { filter: AUDIO_FILTER })
  if (picked.paths.length > 0) await resolvePaths(picked.paths, tracks.value.length === 0)
}

async function openFolder() {
  const folder = await rpc.invoke('dialog.pickFolder')
  if (!folder.path) return
  const listed = await rpc.invoke('files.list', { path: folder.path, kind: 'audio' })
  if (!listed.ok) {
    ElMessage.error(listed.error || '无法读取文件夹')
    return
  }
  await resolvePaths(listed.entries.map((entry) => entry.fullPath), tracks.value.length === 0)
}

async function playIndex(next: number) {
  if (tracks.value.length === 0) return
  const wrapped = ((next % tracks.value.length) + tracks.value.length) % tracks.value.length
  index.value = wrapped
  const track = tracks.value[wrapped]
  const audio = audioRef.value
  if (!audio) return
  audio.src = track.url
  audio.volume = volume.value / 100
  try {
    await audio.play()
    playing.value = true
    status.value = track.path
  } catch (exception) {
    playing.value = false
    status.value = `播放失败：${exception instanceof Error ? exception.message : String(exception)}`
  }
  await loadLyrics(track.path)
}

function togglePlay() {
  const audio = audioRef.value
  if (!audio) return
  if (audio.paused) {
    if (!audio.src && tracks.value.length > 0) void playIndex(index.value >= 0 ? index.value : 0)
    else void audio.play().then(() => { playing.value = true }).catch(() => { playing.value = false })
  } else {
    audio.pause()
    playing.value = false
  }
}

function stopPlayback() {
  const audio = audioRef.value
  if (audio) {
    audio.pause()
    audio.currentTime = 0
  }
  playing.value = false
  position.value = 0
}

function playNext(manual = true) {
  if (tracks.value.length === 0) return
  if (mode.value === 'single' && !manual) {
    if (audioRef.value) {
      audioRef.value.currentTime = 0
      void audioRef.value.play()
    }
    return
  }
  if (mode.value === 'random' && tracks.value.length > 1) {
    let next = index.value
    while (next === index.value) next = Math.floor(Math.random() * tracks.value.length)
    void playIndex(next)
    return
  }
  const next = index.value + 1
  if (next >= tracks.value.length) {
    if (mode.value === 'loop' || manual) void playIndex(0)
    else stopPlayback()
    return
  }
  void playIndex(next)
}

function playPrevious() {
  if (tracks.value.length === 0) return
  if (mode.value === 'random' && tracks.value.length > 1) {
    let previous = index.value
    while (previous === index.value) previous = Math.floor(Math.random() * tracks.value.length)
    void playIndex(previous)
    return
  }
  void playIndex(index.value <= 0 ? tracks.value.length - 1 : index.value - 1)
}

function onSeek(event: Event) {
  const value = Number((event.target as HTMLInputElement).value)
  position.value = value
  if (audioRef.value && duration.value > 0) audioRef.value.currentTime = value
}

function onVolume(event: Event) {
  volume.value = Number((event.target as HTMLInputElement).value)
  if (audioRef.value) audioRef.value.volume = volume.value / 100
  savePlaylist()
}

function removeTrack(target: number) {
  const removingCurrent = target === index.value
  tracks.value.splice(target, 1)
  if (tracks.value.length === 0) {
    stopPlayback()
    index.value = -1
  } else if (removingCurrent) {
    index.value = Math.min(target, tracks.value.length - 1)
    void playIndex(index.value)
  } else if (target < index.value) {
    index.value -= 1
  }
  savePlaylist()
}

function onTimeUpdate() {
  const audio = audioRef.value
  if (!audio) return
  position.value = audio.currentTime
  updateLyric(audio.currentTime * 1000)
}

function onLoadedMetadata() {
  if (audioRef.value) duration.value = audioRef.value.duration || 0
}

function onEnded() {
  playing.value = false
  playNext(false)
}

function updateLyric(milliseconds: number) {
  if (lyrics.value.length === 0) {
    currentLyric.value = ''
    return
  }
  let found = ''
  for (const line of lyrics.value) {
    if (line.time <= milliseconds) found = line.text
    else break
  }
  currentLyric.value = found
}

async function loadLyrics(audioPath: string) {
  lyrics.value = []
  currentLyric.value = ''
  const lrcPath = audioPath.replace(/\.[^.\\/]+$/, '.lrc')
  try {
    const result = await rpc.invoke('text.read', { path: lrcPath })
    if (!result.ok) return
    lyrics.value = parseLrc(result.text)
  } catch {
    // 没有歌词文件
  }
}

function parseLrc(content: string): LyricLine[] {
  const lines: LyricLine[] = []
  for (const raw of content.split(/\r?\n/)) {
    const matches = [...raw.matchAll(/\[(\d{1,2}):(\d{2})(?:[.:](\d{1,3}))?\]/g)]
    if (matches.length === 0) continue
    const text = raw.replace(/\[[^\]]*\]/g, '').trim()
    if (!text) continue
    for (const match of matches) {
      const minutes = Number(match[1])
      const seconds = Number(match[2])
      const fraction = match[3] ? Number(match[3].padEnd(3, '0')) : 0
      lines.push({ time: minutes * 60000 + seconds * 1000 + fraction, text })
    }
  }
  lines.sort((a, b) => a.time - b.time)
  return lines
}

onMounted(async () => {
  if (audioRef.value) audioRef.value.volume = volume.value / 100
  const { paths } = loadPlaylistSettings()
  if (paths.length > 0) await resolvePaths(paths, true, false)
})

onBeforeUnmount(() => {
  stopPlayback()
  savePlaylist()
})
</script>

<template>
  <section class="music-page" data-testid="wx-music-page">
    <header class="page-head">
      <div>
        <h2>WxMusic 音乐播放器</h2>
        <p class="hint">{{ status }}</p>
      </div>
      <div class="head-actions">
        <el-button size="small" @click="openFiles">打开文件</el-button>
        <el-button size="small" @click="openFolder">打开文件夹</el-button>
        <el-button size="small" :disabled="tracks.length === 0" @click="playPrevious">上一首</el-button>
        <el-button size="small" type="primary" :disabled="tracks.length === 0" @click="togglePlay">
          {{ playing ? '暂停' : '播放' }}
        </el-button>
        <el-button size="small" :disabled="tracks.length === 0" @click="playNext(true)">下一首</el-button>
        <el-button size="small" :disabled="tracks.length === 0" @click="stopPlayback">停止</el-button>
        <el-select v-model="mode" size="small" style="width: 90px" @change="savePlaylist">
          <el-option label="顺序" value="order" />
          <el-option label="循环" value="loop" />
          <el-option label="随机" value="random" />
          <el-option label="单曲" value="single" />
        </el-select>
      </div>
    </header>

    <div class="body">
      <div class="player">
        <div class="cover">♪</div>
        <div class="info">
          <h3>{{ current?.name?.replace(/\.[^.]+$/, '') || '未在播放' }}</h3>
          <p class="artist">{{ current?.path || '选择左侧播放列表中的音乐' }}</p>
          <div class="lyric">{{ currentLyric || '（无歌词）' }}</div>
        </div>
      </div>

      <aside class="playlist">
        <header>
          <span>播放列表 · {{ tracks.length }}</span>
          <el-button size="small" text :disabled="tracks.length === 0" @click="clearPlaylist">
            清空
          </el-button>
        </header>
        <button
          v-for="(track, i) in tracks"
          :key="`${track.path}-${i}`"
          type="button"
          class="track"
          :class="{ active: i === index }"
          @click="playIndex(i)"
        >
          <span class="track-name">{{ track.name }}</span>
          <span class="track-size">{{ track.sizeText }}</span>
          <span class="remove" @click.stop="removeTrack(i)">×</span>
        </button>
        <p v-if="tracks.length === 0" class="empty">{{ loading ? '正在解析文件…' : '列表为空' }}</p>
      </aside>
    </div>

    <div class="progress-row">
      <span>{{ formatTime(position) }}</span>
      <input type="range" min="0" :max="progressMax" step="0.1" :value="position" @input="onSeek" />
      <span>{{ formatTime(duration) }}</span>
      <span class="volume-label">音量</span>
      <input type="range" min="0" max="100" step="1" :value="volume" @input="onVolume" />
    </div>

    <audio
      ref="audioRef"
      @timeupdate="onTimeUpdate"
      @loadedmetadata="onLoadedMetadata"
      @play="playing = true"
      @pause="playing = false"
      @ended="onEnded"
    />
  </section>
</template>

<style scoped>
.music-page {
  display: flex;
  flex-direction: column;
  gap: 10px;
  height: 100%;
  min-height: 0;
}

.page-head {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 16px;
}

.page-head h2 {
  margin: 0;
  font-size: 20px;
}

.hint {
  margin: 4px 0 0;
  color: var(--text-muted);
  font-size: 12px;
  word-break: break-all;
}

.head-actions {
  display: flex;
  flex-wrap: wrap;
  gap: 4px;
  justify-content: flex-end;
}

.body {
  display: flex;
  flex: 1;
  gap: 12px;
  min-height: 0;
}

.player {
  display: flex;
  flex: 1;
  gap: 16px;
  align-items: center;
  min-height: 0;
  padding: 18px;
  border: 1px solid var(--border);
  border-radius: 10px;
  background: var(--surface);
}

.cover {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 180px;
  height: 180px;
  border-radius: 10px;
  background: #252529;
  color: #8a8a92;
  font-size: 54px;
}

.info {
  display: flex;
  flex: 1;
  flex-direction: column;
  min-width: 0;
  gap: 6px;
}

.info h3 {
  margin: 0;
  overflow: hidden;
  font-size: 26px;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.artist {
  margin: 0;
  overflow: hidden;
  color: var(--text-muted);
  font-size: 12px;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.lyric {
  margin-top: 18px;
  color: #a1a1aa;
  font-size: 20px;
  line-height: 1.6;
  text-align: center;
}

.playlist {
  display: flex;
  flex-direction: column;
  width: 340px;
  flex-shrink: 0;
  overflow: auto;
  border: 1px solid var(--border);
  border-radius: 10px;
  background: var(--surface);
  padding: 6px;
}

.playlist header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: 6px 8px;
  color: var(--text-muted);
  font-size: 12px;
}

.track {
  display: flex;
  align-items: center;
  gap: 8px;
  width: 100%;
  padding: 7px 8px;
  border: 0;
  border-radius: 6px;
  background: transparent;
  color: var(--text);
  font: inherit;
  font-size: 12px;
  text-align: left;
  cursor: default;
}

.track:hover {
  background: var(--hover);
}

.track.active {
  background: color-mix(in srgb, var(--accent, #2563eb) 18%, transparent);
}

.track-name {
  flex: 1;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.track-size {
  color: var(--text-muted);
  font-size: 11px;
}

.remove {
  color: var(--text-muted);
  font-size: 14px;
  padding: 0 4px;
}

.remove:hover {
  color: #e11d48;
}

.progress-row {
  display: flex;
  align-items: center;
  gap: 10px;
  color: var(--text-muted);
  font-size: 12px;
}

.progress-row input[type='range'] {
  flex: 1;
  accent-color: var(--accent, #2563eb);
}

.progress-row input[type='range']:last-child {
  flex: 0 0 120px;
}

.volume-label {
  margin-left: 8px;
}

.empty {
  padding: 24px;
  color: var(--text-muted);
  font-size: 12px;
  text-align: center;
}

audio {
  display: none;
}
</style>
