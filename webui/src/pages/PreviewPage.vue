<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ElMessage } from 'element-plus'
import { rpc } from '@/bridge/rpc'
import type { PreviewData } from '@/bridge/contracts'

const route = useRoute()
const router = useRouter()
const queue = ref<string[]>([])
const index = ref(0)
const data = ref<PreviewData | null>(null)
const loading = ref(false)
const error = ref('')
const showRendered = ref(false)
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
const canPrev = computed(() => index.value > 0)
const canNext = computed(() => index.value < queue.value.length - 1)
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
  try {
    data.value = await rpc.invoke('preview.load', { path })
    if (!data.value.ok)
      error.value = data.value.error ?? '加载失败'
  } catch (exception) {
    error.value = exception instanceof Error ? exception.message : String(exception)
  } finally {
    loading.value = false
  }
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

function goBack() {
  if (route.path !== '/preview') return
  if (window.history.length > 1) router.back()
  else void router.push('/')
}

async function openEntry(entry: { fullPath: string; isDirectory: boolean }) {
  if (entry.isDirectory || !entry.fullPath) {
    if (entry.isDirectory) {
      queue.value = [entry.fullPath]
      index.value = 0
      await load(entry.fullPath)
    }
    return
  }
  queue.value = [entry.fullPath]
  index.value = 0
  await load(entry.fullPath)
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

function onKeydown(event: KeyboardEvent) {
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
      void load(payload.paths[0])
    }),
    rpc.on('preview.closed', () => goBack()),
  )

  try {
    const current = await rpc.invoke('preview.current')
    if (current.paths.length > 0) {
      queue.value = current.paths
      index.value = 0
      await load(current.paths[0])
    } else if (typeof route.query.path === 'string') {
      queue.value = [route.query.path]
      await load(route.query.path)
    }
  } catch (exception) {
    error.value = exception instanceof Error ? exception.message : String(exception)
  }

  window.addEventListener('keydown', onKeydown)
})

onBeforeUnmount(() => {
  for (const unsubscribe of unsubscribers)
    unsubscribe()
  window.removeEventListener('keydown', onKeydown)
})
</script>

<template>
  <section class="preview-page" data-testid="preview-page">
    <header class="preview-header">
      <div class="preview-title">
        <strong>{{ data?.name ?? '文件预览' }}</strong>
        <span v-if="data" class="preview-meta">{{ kindLabel }} · {{ data.sizeText }} · {{ data.path }}</span>
      </div>
      <div class="preview-actions">
        <el-button size="small" text :disabled="!canPrev" @click="go(-1)">← 上一个</el-button>
        <el-button size="small" text :disabled="!canNext" @click="go(1)">下一个 →</el-button>
        <el-button size="small" text @click="openLegacy">旧预览窗</el-button>
        <el-button size="small" text type="danger" @click="close">关闭</el-button>
      </div>
    </header>

    <el-alert v-if="error" type="error" :title="error" show-icon :closable="false" class="preview-alert" />
    <el-alert v-if="data?.notice" type="warning" :title="data.notice" show-icon :closable="false" class="preview-alert" />

    <div v-loading="loading" class="preview-body">
      <template v-if="data">
        <div v-if="isImage" class="image-view">
          <img v-if="data.fileUrl" :src="data.fileUrl" :alt="data.name" />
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
            <el-button v-if="data.directory" size="small" @click="load(data.directory)">上级目录</el-button>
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
          <pre>{{ data.hexText }}</pre>
          <div v-if="data.truncated" class="preview-meta">仅显示前 64 KB</div>
        </div>

        <div v-else-if="isText" class="text-view">
          <div class="text-bar">
            <span class="preview-meta">{{ data.encoding || '文本' }}</span>
            <el-button
              v-if="kind === 'WebPage' && data.fileUrl"
              size="small"
              text
              @click="showRendered = !showRendered"
            >
              {{ showRendered ? '查看源码' : '渲染网页' }}
            </el-button>
          </div>
          <iframe
            v-if="kind === 'WebPage' && showRendered && data.fileUrl"
            :src="data.fileUrl"
            class="html-view"
            sandbox="allow-scripts"
            title="网页预览"
          />
          <pre v-else>{{ data.text }}</pre>
        </div>

        <div v-else-if="isDocument" class="empty-view">
          <p>Office 预览暂未迁移到 Vue。</p>
          <el-button type="primary" @click="openLegacy">用旧预览窗口打开</el-button>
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
}

.preview-title {
  display: flex;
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
  gap: 2px;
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

.image-view img {
  max-width: 100%;
  max-height: calc(100vh - 150px);
  object-fit: contain;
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
  margin-bottom: 6px;
}

.text-view pre {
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

.html-view {
  flex: 1;
  width: 100%;
  min-height: 0;
  border: 1px solid var(--border);
  border-radius: var(--radius-sm);
  background: #fff;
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
