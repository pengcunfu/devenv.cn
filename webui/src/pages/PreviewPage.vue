<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ElMessage } from 'element-plus'
import { rpc } from '@/bridge/rpc'
import type { PreviewData } from '@/bridge/contracts'
import OfficePreview from '@/components/preview/OfficePreview.vue'

const route = useRoute()
const router = useRouter()
const queue = ref<string[]>([])
const index = ref(0)
const data = ref<PreviewData | null>(null)
const loading = ref(false)
const error = ref('')
const showRendered = ref(false)
const showMarkdownRendered = ref(false)
const markdownHtml = ref('')
const editing = ref(false)
const editText = ref('')
const saving = ref(false)
const hexEditing = ref(false)
const hexDraft = ref('')
const smallMode = ref(false)
const maximized = ref(false)
const imageScale = ref(1)
const imageX = ref(0)
const imageY = ref(0)
const imageDragging = ref(false)
const folderHistory = ref<string[]>([])
const folderIndex = ref(-1)
const dragStart = { x: 0, y: 0, imageX: 0, imageY: 0 }
let goHomeAfterClose = false
const unsubscribers: Array<() => void> = []

const currentPath = computed(() => queue.value[index.value] ?? '')
const kind = computed(() => data.value?.kind ?? '')
const isFolder = computed(() => kind.value === 'folder' || kind.value === 'Archive')
const isImage = computed(() => kind.value === 'Image' || kind.value === 'Svg')
const isAudio = computed(() => kind.value === 'Audio')
const isVideo = computed(() => kind.value === 'Video')
const isPdf = computed(() => kind.value === 'Pdf')
const isFont = computed(() => kind.value === 'Font')
const isText = computed(() => ['Text', 'Code', 'Markdown', 'WebPage', 'Csv'].includes(kind.value))
const isCsv = computed(() => kind.value === 'Csv')
const isBinary = computed(() => kind.value === 'Binary')
const isDocument = computed(() => kind.value === 'Document')
const officeType = computed<'docx' | 'excel' | 'pptx' | ''>(() => {
  const extension = (data.value?.name ?? '').toLowerCase().split('.').pop() ?? ''
  if (extension === 'docx' || extension === 'docm') return 'docx'
  if (extension === 'xlsx' || extension === 'xlsm' || extension === 'xls') return 'excel'
  if (extension === 'pptx' || extension === 'pptm') return 'pptx'
  return ''
})
const canPrev = computed(() => index.value > 0)
const canNext = computed(() => index.value < queue.value.length - 1)
const canEdit = computed(() => ['Text', 'Code', 'Markdown', 'Csv'].includes(kind.value))
const canFolderBack = computed(() => folderIndex.value > 0)
const canFolderForward = computed(
  () => folderIndex.value >= 0 && folderIndex.value < folderHistory.value.length - 1,
)
const entries = computed(() => data.value?.entries ?? [])

const kindLabel = computed(() => {
  const map: Record<string, string> = {
    Text: '文本', Code: '代码', Markdown: 'Markdown', WebPage: '网页', Csv: '表格',
    Image: '图片', Svg: 'SVG', Audio: '音频', Video: '视频', Pdf: 'PDF',
    Font: '字体', Archive: '压缩包', Binary: '二进制', Document: '文档',
    folder: '文件夹', Unknown: '未知',
  }
  return map[kind.value] ?? kind.value
})

const csvRows = computed(() => parseCsv(data.value?.text ?? ''))

async function load(path: string | undefined) {
  if (!path) return
  loading.value = true
  error.value = ''
  showRendered.value = false
  showMarkdownRendered.value = false
  markdownHtml.value = ''
  editing.value = false
  hexEditing.value = false
  hexDraft.value = ''
  resetImageTransform()
  try {
    data.value = await rpc.invoke('preview.load', { path })
    if (!data.value.ok)
      error.value = data.value.error ?? '加载失败'
    if (data.value.kind === 'folder' && folderHistory.value.length === 0) {
      folderHistory.value = [path]
      folderIndex.value = 0
    }
  } catch (exception) {
    error.value = exception instanceof Error ? exception.message : String(exception)
  } finally {
    loading.value = false
  }
}

async function openFolder(path: string, record = true) {
  if (!path) return
  if (record) {
    folderHistory.value = folderHistory.value.slice(0, folderIndex.value + 1)
    folderHistory.value.push(path)
    folderIndex.value = folderHistory.value.length - 1
  }
  await load(path)
}

async function goFolder(delta: number) {
  const next = folderIndex.value + delta
  if (next < 0 || next >= folderHistory.value.length) return
  folderIndex.value = next
  await load(folderHistory.value[next])
}

function go(delta: number) {
  const next = index.value + delta
  if (next < 0 || next >= queue.value.length) return
  index.value = next
  void load(queue.value[next])
}

async function close() {
  try {
    await rpc.invoke('preview.close')
  } catch {
    // 由 preview.closed 事件负责返回
  }
}

/** 退出预览并回到 SPA 首页，不受浏览器历史栈影响。 */
async function backHome() {
  goHomeAfterClose = true
  try {
    await rpc.invoke('preview.close')
  } catch {
    // 继续走本地跳转
  }
  if (route.path === '/preview') {
    goHomeAfterClose = false
    await router.push('/')
  }
}

async function toggleSmall() {
  try {
    const result = await rpc.invoke('preview.toggleSmall')
    smallMode.value = result.small
  } catch (exception) {
    ElMessage.error(exception instanceof Error ? exception.message : String(exception))
  }
}

function minimizeWindow() {
  void rpc.invoke('window.minimize').catch(() => {})
}

async function toggleMaximizeWindow() {
  try {
    const result = await rpc.invoke('window.toggleMaximize')
    maximized.value = result.maximized
  } catch {
    // 宿主未就绪时忽略
  }
}

/** 标题栏拖拽交给宿主走系统移动循环，支持贴边与最大化还原。 */
const windowDrag = { armed: false, startX: 0, startY: 0 }

function startWindowDrag(event: PointerEvent) {
  if (event.button !== 0) return
  const target = event.target as HTMLElement | null
  if (target?.closest('button, a, input, textarea, select')) return
  windowDrag.armed = true
  windowDrag.startX = event.clientX
  windowDrag.startY = event.clientY
  window.addEventListener('pointermove', onWindowDragMove)
  window.addEventListener('pointerup', endWindowDrag)
  window.addEventListener('pointercancel', endWindowDrag)
}

/** 手指/鼠标确实拖动后才进入系统移动循环，避免单纯点击标题栏时卡在拖动态。 */
function onWindowDragMove(event: PointerEvent) {
  if (!windowDrag.armed) return
  if (Math.abs(event.clientX - windowDrag.startX) < 4
    && Math.abs(event.clientY - windowDrag.startY) < 4)
    return
  endWindowDrag()
  void rpc.invoke('window.drag').catch(() => {})
}

function endWindowDrag() {
  windowDrag.armed = false
  window.removeEventListener('pointermove', onWindowDragMove)
  window.removeEventListener('pointerup', endWindowDrag)
  window.removeEventListener('pointercancel', endWindowDrag)
}

function goBack() {
  if (route.path !== '/preview') return
  if (window.history.length > 1) router.back()
  else void router.push('/')
}

async function openEntry(entry: { fullPath: string; isDirectory: boolean }) {
  if (entry.isDirectory || !entry.fullPath) {
    if (entry.isDirectory)
      await openFolder(entry.fullPath)
    return
  }
  queue.value = [entry.fullPath]
  index.value = 0
  await load(entry.fullPath)
}

function startEdit() {
  if (!data.value) return
  editText.value = data.value.text ?? ''
  showMarkdownRendered.value = false
  editing.value = true
}

function cancelEdit() {
  editing.value = false
  editText.value = ''
}

async function saveText() {
  if (!data.value?.path || saving.value) return
  saving.value = true
  try {
    const result = await rpc.invoke('preview.saveText', {
      path: data.value.path,
      text: editText.value,
    })
    if (!result.ok) {
      ElMessage.error(result.error ?? '保存失败')
      return
    }
    data.value = { ...data.value, text: editText.value, size: result.size ?? data.value.size }
    editing.value = false
    ElMessage.success('已保存')
  } catch (exception) {
    ElMessage.error(exception instanceof Error ? exception.message : String(exception))
  } finally {
    saving.value = false
  }
}

function startHexEdit() {
  if (!data.value || data.value.truncated)
    return
  hexDraft.value = data.value.hex ?? ''
  hexEditing.value = true
}

async function saveHex() {
  if (!data.value?.path || saving.value) return
  saving.value = true
  try {
    const result = await rpc.invoke('preview.saveHex', {
      path: data.value.path,
      hex: hexDraft.value,
    })
    if (!result.ok) {
      ElMessage.error(result.error ?? '保存失败')
      return
    }
    hexEditing.value = false
    ElMessage.success('已保存')
    await load(data.value.path)
  } catch (exception) {
    ElMessage.error(exception instanceof Error ? exception.message : String(exception))
  } finally {
    saving.value = false
  }
}

function resetImageTransform() {
  imageScale.value = 1
  imageX.value = 0
  imageY.value = 0
}

function zoomImage(factor: number) {
  imageScale.value = Math.min(8, Math.max(0.1, imageScale.value * factor))
}

function onImageWheel(event: WheelEvent) {
  zoomImage(event.deltaY < 0 ? 1.15 : 1 / 1.15)
}

function onImagePointerDown(event: PointerEvent) {
  const target = event.currentTarget as HTMLElement
  target.setPointerCapture(event.pointerId)
  imageDragging.value = true
  dragStart.x = event.clientX
  dragStart.y = event.clientY
  dragStart.imageX = imageX.value
  dragStart.imageY = imageY.value
}

function onImagePointerMove(event: PointerEvent) {
  if (!imageDragging.value) return
  imageX.value = dragStart.imageX + (event.clientX - dragStart.x)
  imageY.value = dragStart.imageY + (event.clientY - dragStart.y)
}

function onImagePointerUp(event: PointerEvent) {
  imageDragging.value = false
  const target = event.currentTarget as HTMLElement
  if (target.hasPointerCapture(event.pointerId))
    target.releasePointerCapture(event.pointerId)
}

async function openLegacy() {
  if (!data.value?.path) return
  try {
    const result = await rpc.invoke('preview.openLegacy', { path: data.value.path })
    if (!result.ok) ElMessage.warning(result.message)
  } catch (exception) {
    ElMessage.error(exception instanceof Error ? exception.message : String(exception))
  }
}

async function toggleMarkdown() {
  if (showMarkdownRendered.value) {
    showMarkdownRendered.value = false
    return
  }
  if (!data.value?.path) return
  try {
    const result = await rpc.invoke('preview.markdown', { path: data.value.path })
    if (!result.ok) {
      ElMessage.warning(result.error ?? 'Markdown 渲染失败')
      return
    }
    markdownHtml.value = result.html ?? ''
    showMarkdownRendered.value = true
  } catch (exception) {
    ElMessage.error(exception instanceof Error ? exception.message : String(exception))
  }
}

function onKeydown(event: KeyboardEvent) {
  const target = event.target as HTMLElement | null
  if (editing.value || hexEditing.value) {
    if (event.key === 'Escape') {
      event.stopPropagation()
      if (editing.value) cancelEdit()
      else hexEditing.value = false
    }
    return
  }
  if (target && ['INPUT', 'TEXTAREA', 'SELECT'].includes(target.tagName))
    return
  if (event.key === 'Escape') {
    void close()
    return
  }
  if (event.key === 'ArrowLeft') go(-1)
  if (event.key === 'ArrowRight') go(1)
}

function parseCsv(text: string): string[][] {
  if (!text) return []
  const delimiter = text.includes('\t') && !text.includes(',') ? '\t' : ','
  const rows: string[][] = []
  let row: string[] = []
  let field = ''
  let quoted = false

  for (let i = 0; i < text.length && rows.length < 500; i++) {
    const char = text[i]
    if (quoted) {
      if (char === '"') {
        if (text[i + 1] === '"') {
          field += '"'
          i++
        } else {
          quoted = false
        }
      } else {
        field += char
      }
      continue
    }

    if (char === '"') {
      quoted = true
    } else if (char === delimiter) {
      row.push(field)
      field = ''
      if (row.length >= 80) break
    } else if (char === '\n') {
      row.push(field)
      rows.push(row)
      row = []
      field = ''
    } else if (char !== '\r') {
      field += char
    }
  }

  if (field.length > 0 || row.length > 0) {
    row.push(field)
    rows.push(row)
  }
  return rows
}

onMounted(async () => {
  unsubscribers.push(
    rpc.on('preview.open', (payload) => {
      queue.value = payload.paths
      index.value = 0
      folderHistory.value = []
      folderIndex.value = -1
      smallMode.value = false
      maximized.value = false
      void load(payload.paths[0])
    }),
    rpc.on('preview.closed', () => {
      if (goHomeAfterClose) {
        goHomeAfterClose = false
        void router.push('/')
        return
      }
      goBack()
    }),
    rpc.on('window.stateChanged', (payload) => {
      maximized.value = payload.maximized
    }),
  )

  try {
    const state = await rpc.invoke('window.state')
    maximized.value = state.maximized
  } catch {
    // 旧宿主没有该方法时按还原状态处理
  }

  try {
    const current = await rpc.invoke('preview.current')
    if (current.paths.length > 0) {
      queue.value = current.paths
      index.value = 0
      folderHistory.value = []
      folderIndex.value = -1
      await load(current.paths[0])
    } else if (typeof route.query.path === 'string') {
      queue.value = [route.query.path]
      folderHistory.value = []
      folderIndex.value = -1
      await load(route.query.path)
    }
  } catch (exception) {
    error.value = exception instanceof Error ? exception.message : String(exception)
  }

  window.addEventListener('keydown', onKeydown)
})

onBeforeUnmount(() => {
  endWindowDrag()
  for (const unsubscribe of unsubscribers)
    unsubscribe()
  window.removeEventListener('keydown', onKeydown)
})
</script>

<template>
  <section class="preview-page" data-testid="preview-page">
    <header
      class="preview-header"
      data-testid="preview-titlebar"
      @pointerdown="startWindowDrag"
      @dblclick="toggleMaximizeWindow"
    >
      <div class="preview-title">
        <strong>{{ data?.name ?? '文件预览' }}</strong>
        <span v-if="data" class="preview-meta">{{ kindLabel }} · {{ data.sizeText }} · {{ data.path }}</span>
      </div>
      <div class="preview-actions" @pointerdown.stop @dblclick.stop>
        <el-button size="small" text @click="backHome">返回主页</el-button>
        <el-button size="small" text :disabled="!canPrev" @click="go(-1)">← 上一个</el-button>
        <el-button size="small" text :disabled="!canNext" @click="go(1)">下一个 →</el-button>
        <el-button size="small" text @click="toggleSmall">{{ smallMode ? '还原' : '小窗' }}</el-button>
        <el-button size="small" text @click="openLegacy">旧预览窗</el-button>
        <span class="window-controls" data-testid="preview-window-controls">
          <button type="button" class="window-control" title="最小化" aria-label="最小化" @click="minimizeWindow">
            <svg viewBox="0 0 10 10" aria-hidden="true"><path d="M2 5h6" /></svg>
          </button>
          <button
            type="button"
            class="window-control"
            :title="maximized ? '还原' : '最大化'"
            :aria-label="maximized ? '还原' : '最大化'"
            @click="toggleMaximizeWindow"
          >
            <svg v-if="maximized" viewBox="0 0 10 10" aria-hidden="true">
              <rect x="1.5" y="3" width="5" height="5" />
              <path d="M4 3V1.5h4.5V6H8" />
            </svg>
            <svg v-else viewBox="0 0 10 10" aria-hidden="true">
              <rect x="2" y="2" width="6" height="6" />
            </svg>
          </button>
          <button type="button" class="window-control window-control--close" title="关闭预览" aria-label="关闭预览" @click="close">
            <svg viewBox="0 0 10 10" aria-hidden="true"><path d="M2.5 2.5l5 5M7.5 2.5l-5 5" /></svg>
          </button>
        </span>
      </div>
    </header>

    <el-alert v-if="error" type="error" :title="error" show-icon :closable="false" class="preview-alert" />
    <el-alert v-if="data?.notice" type="warning" :title="data.notice" show-icon :closable="false" class="preview-alert" />

    <div v-loading="loading" class="preview-body">
      <template v-if="data">
        <div v-if="isImage" class="image-view" @wheel.prevent="onImageWheel">
          <img
            v-if="data.fileUrl"
            :src="data.fileUrl"
            :alt="data.name"
            :class="{ dragging: imageDragging }"
            :style="{ transform: `translate(${imageX}px, ${imageY}px) scale(${imageScale})` }"
            draggable="false"
            @pointerdown="onImagePointerDown"
            @pointermove="onImagePointerMove"
            @pointerup="onImagePointerUp"
            @pointercancel="onImagePointerUp"
          />
          <div class="image-tools">
            <el-button size="small" text @click="zoomImage(1 / 1.15)">−</el-button>
            <span class="preview-meta">{{ Math.round(imageScale * 100) }}%</span>
            <el-button size="small" text @click="zoomImage(1.15)">＋</el-button>
            <el-button size="small" text @click="resetImageTransform">适应窗口</el-button>
          </div>
        </div>

        <div v-else-if="isAudio" class="media-view">
          <audio v-if="data.fileUrl" :src="data.fileUrl" controls autoplay />
        </div>

        <div v-else-if="isVideo" class="media-view">
          <video v-if="data.fileUrl" :src="data.fileUrl" controls />
        </div>

        <iframe v-else-if="isPdf && data.fileUrl" :src="data.fileUrl" class="pdf-view" title="PDF 预览" />

        <div v-else-if="isFont" class="font-view">
          <component :is="'style'">{{ `@font-face { font-family: 'PreviewFont'; src: url('${data.fileUrl}'); }` }}</component>
          <div class="font-sample" :style="{ fontFamily: 'PreviewFont' }">
            <div class="font-large">永 Aa 123</div>
            <div class="font-text">The quick brown fox jumps over the lazy dog. 燧岚开发盒子文件预览。</div>
          </div>
        </div>

        <div v-else-if="isCsv" class="csv-view">
          <el-table :data="csvRows.slice(1)" size="small" height="calc(100vh - 190px)">
            <el-table-column
              v-for="(header, columnIndex) in csvRows[0] ?? []"
              :key="columnIndex"
              :label="header || `列 ${columnIndex + 1}`"
              min-width="140"
              show-overflow-tooltip
            >
              <template #default="{ row }">{{ row[columnIndex] }}</template>
            </el-table-column>
          </el-table>
        </div>

        <div v-else-if="isFolder" class="folder-view">
          <div class="folder-bar">
            <el-button size="small" :disabled="!canFolderBack" @click="goFolder(-1)">后退</el-button>
            <el-button size="small" :disabled="!canFolderForward" @click="goFolder(1)">前进</el-button>
            <el-button v-if="data.directory" size="small" @click="openFolder(data.directory)">上级目录</el-button>
            <span class="preview-meta">{{ entries.length }} 项</span>
          </div>
          <el-table :data="entries" size="small" height="calc(100vh - 230px)" @row-dblclick="openEntry">
            <el-table-column prop="name" label="名称" min-width="260" show-overflow-tooltip />
            <el-table-column prop="kindText" label="类型" width="100" />
            <el-table-column prop="sizeText" label="大小" width="110" />
            <el-table-column prop="modified" label="修改时间" width="170" />
          </el-table>
        </div>

        <div v-else-if="isBinary" class="text-view">
          <div class="text-bar">
            <span class="preview-meta">
              {{ data.truncated ? '仅显示前 64 KB（不可编辑）' : `${data.sizeText} · 十六进制` }}
            </span>
            <div class="text-actions">
              <template v-if="!data.truncated && data.hex">
                <template v-if="hexEditing">
                  <el-button size="small" type="primary" :loading="saving" @click="saveHex">保存</el-button>
                  <el-button size="small" @click="hexEditing = false">取消</el-button>
                </template>
                <el-button v-else size="small" @click="startHexEdit">编辑</el-button>
              </template>
            </div>
          </div>
          <textarea
            v-if="hexEditing"
            v-model="hexDraft"
            class="text-editor hex-editor"
            spellcheck="false"
          />
          <pre v-else>{{ data.hexText }}</pre>
        </div>

        <div v-else-if="isText" class="text-view">
          <div class="text-bar">
            <span class="preview-meta">{{ data.encoding || '文本' }}</span>
            <div class="text-actions">
              <template v-if="canEdit">
                <template v-if="editing">
                  <el-button size="small" type="primary" :loading="saving" @click="saveText">保存</el-button>
                  <el-button size="small" @click="cancelEdit">取消</el-button>
                </template>
                <el-button v-else size="small" @click="startEdit">编辑</el-button>
              </template>
              <el-button
                v-if="kind === 'Markdown' && !editing"
                size="small"
                text
                @click="toggleMarkdown"
              >
                {{ showMarkdownRendered ? '查看源码' : '渲染 Markdown' }}
              </el-button>
              <el-button
                v-if="kind === 'WebPage' && data.fileUrl"
                size="small"
                text
                @click="showRendered = !showRendered"
              >
                {{ showRendered ? '查看源码' : '渲染网页' }}
              </el-button>
            </div>
          </div>
          <textarea
            v-if="editing"
            v-model="editText"
            class="text-editor"
            spellcheck="false"
          />
          <iframe
            v-else-if="kind === 'WebPage' && showRendered && data.fileUrl"
            :src="data.fileUrl"
            class="html-view"
            sandbox="allow-scripts"
            title="网页预览"
          />
          <div
            v-else-if="kind === 'Markdown' && showMarkdownRendered"
            class="markdown-body"
            v-html="markdownHtml"
          />
          <pre v-else>{{ data.text }}</pre>
        </div>

        <OfficePreview
          v-else-if="isDocument && data.fileUrl && officeType"
          :url="data.fileUrl"
          :type="officeType"
          :name="data.name"
        />

        <div v-else-if="isDocument" class="empty-view">
          <p>{{ data.notice || '此 Office 格式暂不支持内置预览。' }}</p>
          <el-button size="small" @click="openLegacy">用旧预览窗口打开</el-button>
        </div>

        <div v-else class="empty-view">
          <p>{{ data.notice || '没有可用的预览方式' }}</p>
          <el-button @click="openLegacy">用旧预览窗口打开</el-button>
        </div>
      </template>
      <div v-else-if="!loading" class="empty-view">没有可预览的文件</div>
    </div>
  </section>
</template>

<style scoped>
.preview-page {
  display: flex;
  flex-direction: column;
  height: 100vh;
  min-height: 0;
  background: var(--app-bg);
  color: var(--text);
}

.preview-header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
  min-height: 44px;
  padding: 6px 12px;
  border-bottom: 1px solid var(--border);
  background: var(--surface);
  cursor: default;
  user-select: none;
  -webkit-user-select: none;
}

.preview-title {
  display: flex;
  flex: 1;
  flex-direction: column;
  min-width: 0;
}

.preview-title strong {
  overflow: hidden;
  font-size: 14px;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.preview-meta {
  overflow: hidden;
  color: var(--text-muted);
  font-size: 11px;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.preview-actions {
  display: flex;
  flex-shrink: 0;
  align-items: center;
  gap: 2px;
}

.window-controls {
  display: inline-flex;
  align-items: center;
  align-self: stretch;
  margin-left: 6px;
  padding-left: 2px;
  border-left: 1px solid var(--border);
}

.window-control {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 34px;
  height: 28px;
  padding: 0;
  border: 0;
  border-radius: 6px;
  background: transparent;
  color: var(--text-secondary, var(--text));
  cursor: default;
}

.window-control svg {
  width: 10px;
  height: 10px;
  fill: none;
  stroke: currentColor;
  stroke-width: 1;
  stroke-linecap: round;
  stroke-linejoin: round;
}

.window-control:hover {
  background: var(--surface-alt, rgba(127, 127, 127, 0.14));
  color: var(--text);
}

.window-control--close:hover {
  background: #e81123;
  color: #fff;
}

.preview-alert {
  margin: 8px 12px 0;
}

.preview-body {
  flex: 1;
  min-height: 0;
  overflow: auto;
  padding: 10px 12px 12px;
}

.image-view,
.media-view {
  display: flex;
  align-items: center;
  justify-content: center;
  height: 100%;
  min-height: 0;
}

.image-view {
  position: relative;
  overflow: hidden;
  touch-action: none;
}

.image-view img {
  max-width: 100%;
  max-height: calc(100vh - 150px);
  transform-origin: center center;
  object-fit: contain;
  cursor: grab;
  user-select: none;
  will-change: transform;
}

.image-view img.dragging {
  cursor: grabbing;
}

.image-tools {
  position: absolute;
  right: 10px;
  bottom: 10px;
  display: flex;
  align-items: center;
  gap: 4px;
  padding: 3px 6px;
  border: 1px solid var(--border);
  border-radius: 8px;
  background: color-mix(in srgb, var(--surface) 88%, transparent);
  backdrop-filter: blur(6px);
}

.media-view audio {
  width: min(680px, 100%);
}

.media-view video {
  max-width: 100%;
  max-height: calc(100vh - 150px);
}

.pdf-view {
  width: 100%;
  height: calc(100vh - 150px);
  border: 1px solid var(--border);
  border-radius: var(--radius-sm);
  background: var(--surface);
}

.font-view {
  height: 100%;
  padding: 24px;
}

.font-large {
  margin-bottom: 18px;
  font-size: 72px;
  line-height: 1.2;
}

.font-text {
  color: var(--text-secondary);
  font-size: 20px;
  line-height: 1.8;
}

.text-view {
  display: flex;
  flex-direction: column;
  height: 100%;
  min-height: 0;
}

.text-bar {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
  margin-bottom: 6px;
}

.text-actions {
  display: flex;
  align-items: center;
  gap: 4px;
}

.text-view pre,
.text-editor {
  flex: 1;
  min-height: 0;
  margin: 0;
  padding: 12px;
  overflow: auto;
  border: 1px solid var(--border);
  border-radius: var(--radius-sm);
  background: var(--surface);
  color: var(--text);
  font-family: var(--font-mono);
  font-size: 12px;
  line-height: 1.6;
  white-space: pre-wrap;
  overflow-wrap: anywhere;
}

.text-editor {
  width: 100%;
  resize: none;
  outline: none;
}

.text-editor:focus {
  border-color: var(--accent, #2563eb);
}

.html-view {
  flex: 1;
  width: 100%;
  min-height: 0;
  border: 1px solid var(--border);
  border-radius: var(--radius-sm);
  background: #fff;
}

.markdown-body {
  flex: 1;
  min-height: 0;
  padding: 18px 24px;
  overflow: auto;
  border: 1px solid var(--border);
  border-radius: var(--radius-sm);
  background: var(--surface);
  color: var(--text);
  font-size: 14px;
  line-height: 1.75;
}

.markdown-body :deep(h1),
.markdown-body :deep(h2),
.markdown-body :deep(h3),
.markdown-body :deep(h4) {
  margin: 1.2em 0 0.5em;
  line-height: 1.35;
}

.markdown-body :deep(h1) { font-size: 26px; }
.markdown-body :deep(h2) { font-size: 21px; }
.markdown-body :deep(h3) { font-size: 17px; }

.markdown-body :deep(p),
.markdown-body :deep(ul),
.markdown-body :deep(ol),
.markdown-body :deep(blockquote),
.markdown-body :deep(pre),
.markdown-body :deep(table) {
  margin: 0 0 12px;
}

.markdown-body :deep(pre) {
  padding: 10px 12px;
  overflow: auto;
  border-radius: 6px;
  background: var(--surface-alt, rgba(127, 127, 127, 0.1));
  font-family: var(--font-mono);
  font-size: 12px;
}

.markdown-body :deep(code) {
  font-family: var(--font-mono);
  font-size: 0.92em;
}

.markdown-body :deep(table) {
  border-collapse: collapse;
}

.markdown-body :deep(th),
.markdown-body :deep(td) {
  padding: 5px 10px;
  border: 1px solid var(--border);
}

.markdown-body :deep(blockquote) {
  margin-left: 0;
  padding-left: 12px;
  border-left: 3px solid var(--border);
  color: var(--text-muted);
}

.markdown-body :deep(img) {
  max-width: 100%;
}

.markdown-body :deep(a) {
  color: var(--accent, #2563eb);
}

.folder-view {
  display: flex;
  flex-direction: column;
  gap: 8px;
}

.folder-bar {
  display: flex;
  align-items: center;
  gap: 10px;
}

.empty-view {
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: 12px;
  height: 100%;
  color: var(--text-muted);
  text-align: center;
}
</style>
