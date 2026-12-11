<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { ElMessage } from 'element-plus'
import { rpc } from '@/bridge/rpc'
import type { ClipboardEntry, ClipboardStats } from '@/bridge/contracts'
import { confirmAction } from '@/utils/tools'

const entries = ref<ClipboardEntry[]>([])
const stats = ref<ClipboardStats | null>(null)
const search = ref('')
const typeFilter = ref('')
const selected = ref<ClipboardEntry | null>(null)
const message = ref('')
let timer: number | undefined

async function load() {
  try {
    const result = await rpc.invoke('clipboard.list', {
      search: search.value || undefined,
      type: typeFilter.value || undefined,
    })
    entries.value = result.items
    stats.value = result.stats
    if (selected.value) {
      selected.value = entries.value.find((entry) => entry.id === selected.value?.id) ?? null
    }
  } catch (error) {
    message.value = error instanceof Error ? error.message : String(error)
  }
}

async function paste(entry: ClipboardEntry) {
  try {
    const result = await rpc.invoke('clipboard.paste', { id: entry.id })
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    message.value = result.message
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function remove(entry: ClipboardEntry) {
  try {
    const result = await rpc.invoke('clipboard.delete', { id: entry.id })
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    selected.value = null
    await load()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function clear(mode: 'all' | 'today' | 'yesterday' | 'daybefore') {
  const typeLabel = typeFilter.value === 'text' ? '文本' : typeFilter.value === 'image' ? '图片' : '全部'
  if (!await confirmAction(`清空「${mode}」的${typeLabel}记录？`, '清空剪贴板历史'))
    return
  try {
    const result = await rpc.invoke('clipboard.clear', {
      mode,
      type: typeFilter.value || undefined,
    })
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    selected.value = null
    await load()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function exportHistory() {
  try {
    const result = await rpc.invoke('clipboard.export')
    if (!result.ok) ElMessage.warning(result.message)
    else if (result.message) ElMessage.success(result.message)
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

watch([search, typeFilter], () => void load())

onMounted(() => {
  void load()
  timer = window.setInterval(() => void load(), 1500)
})

onBeforeUnmount(() => {
  if (timer) window.clearInterval(timer)
})
</script>

<template>
  <section class="clipboard-page" data-testid="clipboard-page">
    <header class="page-header">
      <div>
        <h1>熔岩剪贴板</h1>
        <p>
          保留最近 {{ stats?.retentionDays ?? 3 }} 天的剪贴板历史 · 共 {{ stats?.total ?? 0 }} 条 ·
          文本 {{ stats?.text ?? 0 }} · 图片 {{ stats?.image ?? 0 }}
        </p>
      </div>
      <div class="actions">
        <el-button @click="exportHistory">导出文本</el-button>
        <el-button @click="load">刷新</el-button>
      </div>
    </header>

    <el-card shadow="never" class="tool-card">
      <div class="toolbar">
        <el-input v-model="search" placeholder="搜索剪贴板内容" style="width: 260px" clearable />
        <el-select v-model="typeFilter" style="width: 130px">
          <el-option value="" label="全部类型" />
          <el-option value="text" label="文本" />
          <el-option value="image" label="图片" />
        </el-select>
        <span class="field-hint">清空：</span>
        <el-button size="small" @click="clear('today')">今天</el-button>
        <el-button size="small" @click="clear('yesterday')">昨天</el-button>
        <el-button size="small" @click="clear('daybefore')">前天</el-button>
        <el-button size="small" type="danger" @click="clear('all')">全部</el-button>
        <span class="field-hint">{{ message }}</span>
      </div>
    </el-card>

    <div class="clipboard-grid">
      <el-card shadow="never" class="tool-card list-card">
        <template #header><span>历史（{{ entries.length }}）</span></template>
        <div class="entry-list">
          <div
            v-for="entry in entries"
            :key="entry.id"
            class="entry"
            :class="{ active: selected?.id === entry.id }"
            @click="selected = entry"
          >
            <div class="entry-time">{{ entry.timestamp }}</div>
            <div v-if="entry.isImage" class="entry-image">
              <img v-if="entry.imageUrl" :src="entry.imageUrl" alt="剪贴板图片" loading="lazy" />
              <span v-else class="field-hint">[图片] {{ entry.imagePath }}</span>
            </div>
            <div v-else class="entry-text">{{ entry.text }}</div>
            <div class="entry-actions">
              <el-button size="small" text @click.stop="paste(entry)">复制</el-button>
              <el-button size="small" text type="danger" @click.stop="remove(entry)">删除</el-button>
            </div>
          </div>
          <div v-if="entries.length === 0" class="empty">没有剪贴板记录</div>
        </div>
      </el-card>

      <el-card shadow="never" class="tool-card detail-card">
        <template #header><span>详情</span></template>
        <template v-if="selected">
          <el-descriptions :column="1" border size="small">
            <el-descriptions-item label="时间">{{ selected.timestamp }}</el-descriptions-item>
            <el-descriptions-item label="类型">{{ selected.isImage ? '图片' : '文本' }}</el-descriptions-item>
          </el-descriptions>
          <div v-if="selected.isImage" class="detail-image">
            <img v-if="selected.imageUrl" :src="selected.imageUrl" alt="剪贴板图片" />
            <span v-else class="field-hint">{{ selected.imagePath }}</span>
          </div>
          <pre v-else class="detail-text">{{ selected.text }}</pre>
          <div class="actions">
            <el-button type="primary" @click="paste(selected)">复制到系统剪贴板</el-button>
            <el-button type="danger" @click="remove(selected)">删除</el-button>
          </div>
        </template>
        <div v-else class="empty">选择左侧一条记录查看详情</div>
      </el-card>
    </div>
  </section>
</template>

<style scoped>
.clipboard-page {
  display: flex;
  flex-direction: column;
  gap: 12px;
  max-width: 1180px;
  margin: 0 auto;
}

.page-header {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 20px;
}

.page-header h1 {
  margin: 0 0 6px;
  font-size: 22px;
  font-weight: 650;
}

.page-header p {
  margin: 0;
  color: var(--text-secondary);
}

.actions {
  display: flex;
  gap: 8px;
}

.tool-card {
  border-radius: var(--radius);
}

.toolbar {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
}

.field-hint {
  color: var(--text-muted);
  font-size: 12px;
}

.clipboard-grid {
  display: grid;
  grid-template-columns: minmax(0, 1.05fr) minmax(0, 0.95fr);
  gap: 12px;
}

.list-card,
.detail-card {
  min-height: 520px;
}

.entry-list {
  display: flex;
  flex-direction: column;
  gap: 6px;
  max-height: 560px;
  overflow: auto;
}

.entry {
  padding: 8px 10px;
  border: 1px solid var(--border);
  border-radius: var(--radius-sm);
  cursor: pointer;
}

.entry.active {
  border-color: var(--accent);
  background: var(--accent-soft);
}

.entry-time {
  color: var(--text-muted);
  font-size: 11px;
}

.entry-text {
  margin-top: 4px;
  max-height: 48px;
  overflow: hidden;
  color: var(--text-secondary);
  font-size: 12px;
  line-height: 1.5;
  overflow-wrap: anywhere;
}

.entry-image img {
  max-width: 100%;
  max-height: 120px;
  margin-top: 6px;
  border-radius: 4px;
}

.entry-actions {
  display: flex;
  justify-content: flex-end;
}

.detail-image img {
  max-width: 100%;
  max-height: 420px;
  margin: 12px 0;
  border-radius: var(--radius-sm);
}

.detail-text {
  max-height: 380px;
  margin: 12px 0;
  padding: 12px;
  overflow: auto;
  border: 1px solid var(--border);
  border-radius: var(--radius-sm);
  background: var(--surface-alt);
  color: var(--text);
  font-family: var(--font-mono);
  font-size: 12px;
  white-space: pre-wrap;
  overflow-wrap: anywhere;
}

.empty {
  padding: 24px;
  color: var(--text-muted);
  text-align: center;
}

@media (max-width: 1000px) {
  .clipboard-grid {
    grid-template-columns: 1fr;
  }
}
</style>
