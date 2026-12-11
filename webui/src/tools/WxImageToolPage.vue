<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { ElMessage } from 'element-plus'
import { rpc } from '@/bridge/rpc'
import type { FileListEntry } from '@/bridge/contracts'

const files = ref<FileListEntry[]>([])
const index = ref(-1)
const folder = ref('')
const imageUrl = ref('')
const loading = ref(false)
const error = ref('')
const scale = ref(1)
const rotation = ref(0)
const offsetX = ref(0)
const offsetY = ref(0)
const dragging = ref(false)
const naturalSize = ref(false)
const slideshow = ref(false)
let slideshowTimer: number | undefined
const viewerRef = ref<HTMLElement | null>(null)
const drag = { x: 0, y: 0, offsetX: 0, offsetY: 0 }

const current = computed(() => files.value[index.value])
const zoomText = computed(() => `${Math.round(scale.value * 100)}%`)
const imageStyle = computed(() => ({
  transform: `translate(${offsetX.value}px, ${offsetY.value}px) scale(${scale.value}) rotate(${rotation.value}deg)`,
}))
const imageClass = computed(() => ({ dragging: dragging.value, natural: naturalSize.value }))

const IMAGE_FILTER =
  '图片|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp;*.svg;*.ico;*.tif;*.tiff;*.avif;*.heic|所有文件|*.*'

function directoryOf(path: string) {
  return path.replace(/[\\/][^\\/]*$/, '')
}

async function loadFolder(path: string, selectPath?: string) {
  loading.value = true
  error.value = ''
  try {
    const result = await rpc.invoke('files.list', { path, kind: 'image' })
    if (!result.ok) {
      error.value = result.error || '无法读取文件夹'
      files.value = []
      index.value = -1
      imageUrl.value = ''
      return
    }
    folder.value = result.path || path
    files.value = result.entries
    let target = 0
    if (selectPath) {
      const found = result.entries.findIndex((entry) => entry.fullPath === selectPath)
      if (found >= 0) target = found
    }
    if (result.entries.length > 0) await loadAt(target)
    else {
      index.value = -1
      imageUrl.value = ''
      error.value = '文件夹中没有可显示的图片'
    }
  } catch (exception) {
    error.value = exception instanceof Error ? exception.message : String(exception)
  } finally {
    loading.value = false
  }
}

async function loadAt(next: number) {
  if (files.value.length === 0) return
  const wrapped = ((next % files.value.length) + files.value.length) % files.value.length
  index.value = wrapped
  const url = await rpc.invoke('files.url', { path: files.value[wrapped].fullPath })
  imageUrl.value = url.ok && url.url ? url.url : ''
  resetTransform()
  if (!url.ok) error.value = url.error || '无法打开图片'
  else error.value = ''
}

async function openFile() {
  const picked = await rpc.invoke('dialog.pickFiles', { filter: IMAGE_FILTER })
  const path = picked.paths[0]
  if (!path) return
  await loadFolder(directoryOf(path), path)
}

async function openFolder() {
  const picked = await rpc.invoke('dialog.pickFolder')
  if (picked.path) await loadFolder(picked.path)
}

function resetTransform() {
  scale.value = 1
  rotation.value = 0
  offsetX.value = 0
  offsetY.value = 0
  naturalSize.value = false
}

function showActualSize() {
  naturalSize.value = true
  scale.value = 1
  offsetX.value = 0
  offsetY.value = 0
}

function stopSlideshow() {
  slideshow.value = false
  if (slideshowTimer !== undefined) {
    window.clearInterval(slideshowTimer)
    slideshowTimer = undefined
  }
}

function toggleSlideshow() {
  if (slideshow.value) {
    stopSlideshow()
    return
  }
  if (files.value.length < 2) {
    ElMessage.info('至少需要两张图片才能放映')
    return
  }
  slideshow.value = true
  slideshowTimer = window.setInterval(() => { void loadAt(index.value + 1) }, 3000)
}

function zoomBy(factor: number) {
  scale.value = Math.min(12, Math.max(0.05, scale.value * factor))
}

function onWheel(event: WheelEvent) {
  event.preventDefault()
  zoomBy(event.deltaY < 0 ? 1.15 : 1 / 1.15)
}

function onPointerDown(event: PointerEvent) {
  const target = event.currentTarget as HTMLElement
  target.setPointerCapture(event.pointerId)
  dragging.value = true
  drag.x = event.clientX
  drag.y = event.clientY
  drag.offsetX = offsetX.value
  drag.offsetY = offsetY.value
}

function onPointerMove(event: PointerEvent) {
  if (!dragging.value) return
  offsetX.value = drag.offsetX + (event.clientX - drag.x)
  offsetY.value = drag.offsetY + (event.clientY - drag.y)
}

function onPointerUp(event: PointerEvent) {
  dragging.value = false
  const target = event.currentTarget as HTMLElement
  if (target.hasPointerCapture(event.pointerId)) target.releasePointerCapture(event.pointerId)
}

function rotateBy(degrees: number) {
  rotation.value = (rotation.value + degrees + 360) % 360
}

async function toggleFullscreen() {
  const element = viewerRef.value
  if (!element) return
  if (document.fullscreenElement) await document.exitFullscreen()
  else await element.requestFullscreen()
}

function onKeydown(event: KeyboardEvent) {
  const target = event.target as HTMLElement | null
  if (target && ['INPUT', 'TEXTAREA', 'SELECT'].includes(target.tagName)) return
  if (event.key === 'ArrowLeft' || event.key === 'ArrowUp') {
    void loadAt(index.value - 1)
  } else if (event.key === 'ArrowRight' || event.key === 'ArrowDown' || event.key === ' ') {
    void loadAt(index.value + 1)
  } else if (event.key === 'Escape' && document.fullscreenElement) {
    void document.exitFullscreen()
  }
}

onMounted(() => window.addEventListener('keydown', onKeydown))
onBeforeUnmount(() => {
  window.removeEventListener('keydown', onKeydown)
  stopSlideshow()
})
</script>

<template>
  <section class="image-page" data-testid="wx-image-page">
    <header class="page-head">
      <div>
        <h2>WxImage 图片查看器</h2>
        <p class="hint">{{ folder || '打开图片或文件夹；支持滚轮缩放、拖动、旋转与全屏。' }}</p>
      </div>
      <div class="head-actions">
        <el-button size="small" @click="openFile">打开图片</el-button>
        <el-button size="small" @click="openFolder">打开文件夹</el-button>
        <el-button size="small" :disabled="files.length === 0" @click="loadAt(index - 1)">← 上一张</el-button>
        <el-button size="small" :disabled="files.length === 0" @click="loadAt(index + 1)">下一张 →</el-button>
        <el-button size="small" @click="resetTransform">适应窗口</el-button>
        <el-button size="small" @click="showActualSize">100%</el-button>
        <el-button size="small" @click="zoomBy(1 / 1.15)">−</el-button>
        <el-button size="small" @click="zoomBy(1.15)">＋</el-button>
        <el-button size="small" @click="rotateBy(-90)">左旋</el-button>
        <el-button size="small" @click="rotateBy(90)">右旋</el-button>
        <el-button size="small" :type="slideshow ? 'primary' : 'default'" @click="toggleSlideshow">
          {{ slideshow ? '停止放映' : '幻灯片' }}
        </el-button>
        <el-button size="small" @click="toggleFullscreen">全屏</el-button>
      </div>
    </header>

    <el-alert v-if="error" type="warning" :title="error" show-icon :closable="false" />

    <div class="body">
      <aside class="file-list">
        <button
          v-for="(file, i) in files"
          :key="file.fullPath"
          type="button"
          class="file-item"
          :class="{ active: i === index }"
          @click="loadAt(i)"
        >
          {{ file.name }}
        </button>
        <p v-if="files.length === 0" class="empty">暂无图片</p>
      </aside>

      <div ref="viewerRef" v-loading="loading" class="viewer" @wheel.prevent="onWheel">
        <img
          v-if="imageUrl"
          :src="imageUrl"
          :alt="current?.name || ''"
          :class="imageClass"
          :style="imageStyle"
          draggable="false"
          @pointerdown="onPointerDown"
          @pointermove="onPointerMove"
          @pointerup="onPointerUp"
          @pointercancel="onPointerUp"
        />
        <div v-else class="empty">打开图片或把图片拖进主窗口</div>
      </div>
    </div>

    <footer class="status">
      <span>{{ current ? `${current.name} · ${current.kindText} · ${current.sizeText}` : '未打开图片' }}</span>
      <span v-if="files.length">第 {{ index + 1 }} / {{ files.length }} 张 · {{ zoomText }} · 旋转 {{ rotation }}°</span>
    </footer>
  </section>
</template>

<style scoped>
.image-page {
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
  justify-content: flex-end;
  gap: 4px;
}

.body {
  display: flex;
  flex: 1;
  gap: 10px;
  min-height: 0;
}

.file-list {
  width: 220px;
  flex-shrink: 0;
  overflow: auto;
  border: 1px solid var(--border);
  border-radius: 8px;
  background: var(--surface);
  padding: 4px;
}

.file-item {
  display: block;
  width: 100%;
  padding: 6px 8px;
  overflow: hidden;
  border: 0;
  border-radius: 6px;
  background: transparent;
  color: var(--text);
  font: inherit;
  font-size: 12px;
  text-align: left;
  text-overflow: ellipsis;
  white-space: nowrap;
  cursor: default;
}

.file-item:hover {
  background: var(--hover);
}

.file-item.active {
  background: var(--accent, #2563eb);
  color: #fff;
}

.viewer {
  position: relative;
  display: flex;
  flex: 1;
  align-items: center;
  justify-content: center;
  min-height: 0;
  overflow: hidden;
  border: 1px solid var(--border);
  border-radius: 8px;
  background: #18181b;
  touch-action: none;
}

.viewer img {
  max-width: 100%;
  max-height: 100%;
  transform-origin: center center;
  object-fit: contain;
  user-select: none;
  cursor: grab;
  will-change: transform;
}

.viewer img.natural {
  max-width: none;
  max-height: none;
}

.viewer img.dragging {
  cursor: grabbing;
}

.status {
  display: flex;
  justify-content: space-between;
  gap: 12px;
  color: var(--text-muted);
  font-size: 12px;
}

.empty {
  color: var(--text-muted);
  font-size: 12px;
  text-align: center;
}
</style>
