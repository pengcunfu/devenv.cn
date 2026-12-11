<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { ElMessage } from 'element-plus'
import { rpc } from '@/bridge/rpc'

const VIDEO_FILTER =
  '视频文件|*.mp4;*.mkv;*.avi;*.mov;*.wmv;*.webm;*.m4v;*.flv;*.ts;*.mpg;*.mpeg|所有文件|*.*'

const videoRef = ref<HTMLVideoElement | null>(null)
const source = ref('')
const fileName = ref('')
const playing = ref(false)
const status = ref('打开视频文件，或把视频拖进主窗口')
const volume = ref(80)

const hasVideo = computed(() => source.value.length > 0)

async function openFile() {
  const picked = await rpc.invoke('dialog.pickFiles', { filter: VIDEO_FILTER })
  const path = picked.paths[0]
  if (!path) return
  const resolved = await rpc.invoke('files.url', { path })
  if (!resolved.ok || !resolved.url) {
    ElMessage.error(resolved.error || '无法打开视频')
    return
  }
  source.value = resolved.url
  fileName.value = path.replace(/^.*[\\/]/, '')
  status.value = path
  playing.value = false
  const video = videoRef.value
  if (video) {
    video.volume = volume.value / 100
    try {
      await video.play()
      playing.value = true
    } catch {
      playing.value = false
    }
  }
}

function togglePlay() {
  const video = videoRef.value
  if (!video || !hasVideo.value) return
  if (video.paused) void video.play()
  else video.pause()
}

function stopPlayback() {
  const video = videoRef.value
  if (!video) return
  video.pause()
  video.currentTime = 0
  playing.value = false
}

async function toggleFullscreen() {
  const video = videoRef.value
  if (!video) return
  if (document.fullscreenElement) await document.exitFullscreen()
  else await video.requestFullscreen()
}

function onVolume(event: Event) {
  volume.value = Number((event.target as HTMLInputElement).value)
  if (videoRef.value) videoRef.value.volume = volume.value / 100
}

function onKeydown(event: KeyboardEvent) {
  const target = event.target as HTMLElement | null
  if (target && ['INPUT', 'TEXTAREA', 'SELECT'].includes(target.tagName)) return
  if (event.key === ' ' && hasVideo.value) {
    event.preventDefault()
    togglePlay()
  } else if (event.key === 'Escape' && document.fullscreenElement) {
    void document.exitFullscreen()
  }
}

onMounted(() => window.addEventListener('keydown', onKeydown))
onBeforeUnmount(() => window.removeEventListener('keydown', onKeydown))
</script>

<template>
  <section class="video-page" data-testid="wx-video-page">
    <header class="page-head">
      <div>
        <h2>WxVideo 视频播放器</h2>
        <p class="hint">{{ status }}</p>
      </div>
      <div class="head-actions">
        <el-button size="small" @click="openFile">打开视频</el-button>
        <el-button size="small" :disabled="!hasVideo" @click="togglePlay">{{ playing ? '暂停' : '播放' }}</el-button>
        <el-button size="small" :disabled="!hasVideo" @click="stopPlayback">停止</el-button>
        <el-button size="small" :disabled="!hasVideo" @click="toggleFullscreen">全屏</el-button>
      </div>
    </header>

    <div class="stage">
      <video
        v-show="hasVideo"
        ref="videoRef"
        :src="source"
        controls
        @play="playing = true"
        @pause="playing = false"
        @ended="playing = false"
        @dblclick="toggleFullscreen"
      />
      <div v-if="!hasVideo" class="empty">打开视频文件开始播放</div>
    </div>

    <footer class="status">
      <span>{{ fileName || '未打开视频' }}</span>
      <label class="volume">
        音量
        <input type="range" min="0" max="100" step="1" :value="volume" @input="onVolume" />
      </label>
    </footer>
  </section>
</template>

<style scoped>
.video-page {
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
  gap: 4px;
  flex-wrap: wrap;
  justify-content: flex-end;
}

.stage {
  display: flex;
  flex: 1;
  align-items: center;
  justify-content: center;
  min-height: 0;
  overflow: hidden;
  border: 1px solid var(--border);
  border-radius: 10px;
  background: #000;
}

.stage video {
  width: 100%;
  height: 100%;
  object-fit: contain;
  background: #000;
}

.empty {
  color: #8a8a92;
  font-size: 13px;
}

.status {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  color: var(--text-muted);
  font-size: 12px;
  word-break: break-all;
}

.volume {
  display: flex;
  flex-shrink: 0;
  align-items: center;
  gap: 8px;
}

.volume input {
  width: 140px;
  accent-color: var(--accent, #2563eb);
}
</style>
