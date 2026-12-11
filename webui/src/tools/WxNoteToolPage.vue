<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref } from 'vue'
import { onBeforeRouteLeave } from 'vue-router'
import { ElMessage, ElMessageBox } from 'element-plus'
import { rpc } from '@/bridge/rpc'
import type { NoteTextDocument } from '@/bridge/contracts'

const editorRef = ref<HTMLTextAreaElement | null>(null)
const text = ref('')
const path = ref('')
const fileName = ref('未命名')
const encoding = ref('UTF-8')
const lineEnding = ref('CRLF')
const encodings = ref<string[]>(['UTF-8', 'UTF-8 (BOM)', 'UTF-16 LE', 'UTF-16 BE', 'GB18030', '系统默认 (GBK)'])
const modified = ref(false)
const loading = ref(false)
const saving = ref(false)
const wordWrap = ref(true)
const fontSize = ref(13)
const message = ref('')
const showFind = ref(false)
const findText = ref('')
const replaceText = ref('')
const findStart = ref(0)
const recentFiles = ref<string[]>([])

const stats = ref({ line: 1, column: 1, chars: 0 })

const TEXT_FILTER =
  '文本文件|*.txt;*.md;*.log;*.json;*.csv;*.ini;*.xml;*.html;*.css;*.js;*.ts;*.py;*.cpp;*.h|所有文件|*.*'

const title = computed(() => `${modified.value ? '*' : ''}${fileName.value}`)

function refreshStats() {
  const editor = editorRef.value
  if (!editor) {
    stats.value = { line: 1, column: 1, chars: text.value.length }
    return
  }
  const position = editor.selectionStart
  const before = text.value.slice(0, position)
  const line = before.split('\n').length
  const column = position - before.lastIndexOf('\n')
  stats.value = { line, column, chars: text.value.length }
}

function onInput() {
  modified.value = true
  refreshStats()
}

function applyDocument(document: NoteTextDocument) {
  text.value = document.text
  path.value = ''
  fileName.value = document.name || '未命名'
  encoding.value = document.encoding
  lineEnding.value = document.lineEnding
  modified.value = false
  message.value = ''
  nextTick(() => {
    editorRef.value?.setSelectionRange(0, 0)
    refreshStats()
  })
}

async function openFile() {
  if (!(await confirmDiscard())) return
  const picked = await rpc.invoke('dialog.pickFiles', { filter: TEXT_FILTER })
  const selected = picked.paths[0]
  if (!selected) return
  await loadPath(selected)
}

async function loadPath(selected: string) {
  loading.value = true
  try {
    const document = await rpc.invoke('text.read', { path: selected })
    if (!document.ok) {
      ElMessage.error(document.error || '打开失败')
      return
    }
    applyDocument(document)
    path.value = selected
    fileName.value = document.name || selected
    rememberRecent(selected)
  } catch (exception) {
    ElMessage.error(exception instanceof Error ? exception.message : String(exception))
  } finally {
    loading.value = false
  }
}

function rememberRecent(target: string) {
  if (!target) return
  recentFiles.value = [target, ...recentFiles.value.filter((item) => item !== target)].slice(0, 10)
  try {
    localStorage.setItem('wx-note-recent', JSON.stringify(recentFiles.value))
  } catch {
    // 私密模式下忽略
  }
}

async function openRecent(target: string) {
  if (!(await confirmDiscard())) return
  await loadPath(target)
}

async function saveFile() {
  if (!path.value) {
    await saveFileAs()
    return
  }
  await writeTo(path.value)
}

async function saveFileAs() {
  const saved = await rpc.invoke('dialog.saveFile', {
    suggested: fileName.value === '未命名' ? '未命名.txt' : fileName.value,
    filter: '文本文件|*.txt|Markdown|*.md|所有文件|*.*',
  })
  if (!saved.path) return
  await writeTo(saved.path)
  path.value = saved.path
  fileName.value = saved.path.replace(/^.*[\\/]/, '')
}

async function writeTo(target: string) {
  saving.value = true
  try {
    const result = await rpc.invoke('text.write', {
      path: target,
      text: text.value,
      encoding: encoding.value,
      lineEnding: lineEnding.value,
    })
    if (!result.ok) {
      ElMessage.error(result.message || '保存失败')
      return
    }
    modified.value = false
    message.value = `已保存 · ${new Date().toLocaleTimeString()}`
    rememberRecent(target)
    ElMessage.success('已保存')
  } catch (exception) {
    ElMessage.error(exception instanceof Error ? exception.message : String(exception))
  } finally {
    saving.value = false
  }
}

async function newFile() {
  if (!(await confirmDiscard())) return
  text.value = ''
  path.value = ''
  fileName.value = '未命名'
  encoding.value = 'UTF-8'
  lineEnding.value = 'CRLF'
  modified.value = false
  message.value = ''
  nextTick(refreshStats)
}

async function confirmDiscard(): Promise<boolean> {
  if (!modified.value) return true
  try {
    await ElMessageBox.confirm('当前文件有未保存的修改，是否放弃？', 'WxNote', {
      confirmButtonText: '放弃修改',
      cancelButtonText: '取消',
      type: 'warning',
    })
    modified.value = false
    return true
  } catch {
    return false
  }
}

function selectRange(start: number, length: number) {
  const editor = editorRef.value
  if (!editor) return
  editor.focus()
  editor.setSelectionRange(start, start + length)
  findStart.value = start + length
  refreshStats()
}

function findNext() {
  const needle = findText.value
  if (!needle) return
  let position = text.value.indexOf(needle, findStart.value)
  if (position < 0) position = text.value.indexOf(needle)
  if (position < 0) {
    ElMessage.info('未找到匹配内容')
    return
  }
  selectRange(position, needle.length)
}

function replaceCurrent() {
  const needle = findText.value
  if (!needle) return
  const editor = editorRef.value
  if (!editor) return
  const start = editor.selectionStart
  const selected = text.value.slice(start, editor.selectionEnd)
  if (selected === needle) {
    text.value = text.value.slice(0, start) + replaceText.value + text.value.slice(editor.selectionEnd)
    modified.value = true
    selectRange(start, replaceText.value.length)
    findStart.value = start + replaceText.value.length
  }
  findNext()
}

function replaceAll() {
  const needle = findText.value
  if (!needle) return
  const count = text.value.split(needle).length - 1
  text.value = text.value.split(needle).join(replaceText.value)
  modified.value = count > 0
  refreshStats()
  ElMessage.success(`已替换 ${count} 处`)
}

function changeFontSize(delta: number) {
  fontSize.value = Math.min(40, Math.max(9, fontSize.value + delta))
}

function onKeydown(event: KeyboardEvent) {
  if (!(event.ctrlKey || event.metaKey)) return
  const key = event.key.toLowerCase()
  if (key === 's') {
    event.preventDefault()
    void saveFile()
  } else if (key === 'o') {
    event.preventDefault()
    void openFile()
  } else if (key === 'f') {
    event.preventDefault()
    showFind.value = true
  } else if (key === 'n') {
    event.preventDefault()
    void newFile()
  }
}

onMounted(async () => {
  window.addEventListener('keydown', onKeydown)
  try {
    const result = await rpc.invoke('text.encodings')
    if (result.encodings.length > 0) encodings.value = result.encodings
  } catch {
    // 使用默认编码列表
  }
  try {
    const saved = JSON.parse(localStorage.getItem('wx-note-recent') || '[]')
    if (Array.isArray(saved)) recentFiles.value = saved.filter((item) => typeof item === 'string').slice(0, 10)
  } catch {
    recentFiles.value = []
  }
  refreshStats()
})

onBeforeUnmount(() => window.removeEventListener('keydown', onKeydown))

onBeforeRouteLeave(async () => {
  if (!modified.value) return true
  return confirmDiscard()
})
</script>

<template>
  <section class="note-page" data-testid="wx-note-page">
    <header class="page-head">
      <div>
        <h2>WxNote 记事本</h2>
        <p class="hint">{{ path || '未命名文件' }} · {{ message || 'Ctrl+S 保存，Ctrl+O 打开' }}</p>
      </div>
      <div class="head-actions">
        <el-button size="small" @click="newFile">新建</el-button>
        <el-button size="small" @click="openFile">打开</el-button>
        <el-dropdown v-if="recentFiles.length > 0" @command="openRecent">
          <el-button size="small">最近</el-button>
          <template #dropdown>
            <el-dropdown-menu>
              <el-dropdown-item v-for="file in recentFiles" :key="file" :command="file">
                {{ file }}
              </el-dropdown-item>
            </el-dropdown-menu>
          </template>
        </el-dropdown>
        <el-button size="small" type="primary" :loading="saving" @click="saveFile">保存</el-button>
        <el-button size="small" @click="saveFileAs">另存为</el-button>
        <el-button size="small" @click="showFind = !showFind">查找 / 替换</el-button>
      </div>
    </header>

    <div class="editor-bar">
      <el-select v-model="encoding" size="small" style="width: 150px">
        <el-option v-for="item in encodings" :key="item" :label="item" :value="item" />
      </el-select>
      <el-select v-model="lineEnding" size="small" style="width: 100px">
        <el-option label="CRLF" value="CRLF" />
        <el-option label="LF" value="LF" />
        <el-option label="CR" value="CR" />
      </el-select>
      <el-checkbox v-model="wordWrap">自动换行</el-checkbox>
      <el-button size="small" text @click="changeFontSize(-1)">A−</el-button>
      <el-button size="small" text @click="changeFontSize(1)">A＋</el-button>
      <span class="title">{{ title }}</span>
    </div>

    <div v-if="showFind" class="find-bar">
      <el-input v-model="findText" size="small" placeholder="查找内容" style="width: 180px" @keyup.enter="findNext" />
      <el-input v-model="replaceText" size="small" placeholder="替换为" style="width: 180px" />
      <el-button size="small" @click="findNext">查找下一个</el-button>
      <el-button size="small" @click="replaceCurrent">替换</el-button>
      <el-button size="small" @click="replaceAll">全部替换</el-button>
      <el-button size="small" text @click="findText = ''; replaceText = ''">清空</el-button>
    </div>

    <textarea
      ref="editorRef"
      v-model="text"
      v-loading="loading"
      class="editor"
      :style="{ fontSize: `${fontSize}px`, whiteSpace: wordWrap ? 'pre-wrap' : 'pre' }"
      spellcheck="false"
      @input="onInput"
      @click="refreshStats"
      @keyup="refreshStats"
    />

    <footer class="status">
      <span>行 {{ stats.line }}，列 {{ stats.column }} · {{ stats.chars }} 字符</span>
      <span>{{ encoding }} · {{ lineEnding }}</span>
    </footer>
  </section>
</template>

<style scoped>
.note-page {
  display: flex;
  flex-direction: column;
  gap: 8px;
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

.editor-bar,
.find-bar {
  display: flex;
  align-items: center;
  gap: 8px;
  flex-wrap: wrap;
}

.title {
  margin-left: auto;
  color: var(--text-muted);
  font-size: 12px;
}

.editor {
  flex: 1;
  min-height: 0;
  padding: 12px;
  overflow: auto;
  border: 1px solid var(--border);
  border-radius: 8px;
  outline: none;
  background: var(--surface);
  color: var(--text);
  font-family: var(--font-mono);
  line-height: 1.6;
  resize: none;
  tab-size: 4;
}

.editor:focus {
  border-color: var(--accent, #2563eb);
}

.status {
  display: flex;
  justify-content: space-between;
  color: var(--text-muted);
  font-size: 12px;
}
</style>
