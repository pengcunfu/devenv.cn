<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { ElMessage } from 'element-plus'
import ToolPage from '@/components/tools/ToolPage.vue'
import { rpc } from '@/bridge/rpc'
import type { ProcessRow, ProcessSnapshot } from '@/bridge/contracts'
import { confirmAction } from '@/utils/tools'

const rows = ref<ProcessRow[]>([])
const query = ref('')
const sort = ref('cpu')
const paused = ref(false)
const loading = ref(false)
const message = ref('')
const processCount = ref(0)
const totalMemory = ref('—')
const timestamp = ref('—')
let timer: number | undefined

const filtered = computed(() => {
  const text = query.value.trim().toLowerCase()
  if (!text) return rows.value
  return rows.value.filter((row) =>
    row.displayName.toLowerCase().includes(text)
    || String(row.processId).includes(text)
    || row.pathText.toLowerCase().includes(text),
  )
})

async function load() {
  if (loading.value || paused.value) return
  loading.value = true
  try {
    const snapshot: ProcessSnapshot = await rpc.invoke('process.snapshot', { sort: sort.value })
    rows.value = snapshot.processes
    processCount.value = snapshot.processCount
    totalMemory.value = snapshot.totalMemoryText
    timestamp.value = new Date(snapshot.timestamp).toLocaleTimeString()
    message.value = snapshot.statusHint ?? ''
  } catch (error) {
    message.value = error instanceof Error ? error.message : String(error)
  } finally {
    loading.value = false
  }
}

async function kill(row: ProcessRow, tree: boolean) {
  if (!await confirmAction(`确定结束进程「${row.displayName}」(PID ${row.processId})${tree ? '及其进程树' : ''} 吗？`, '结束进程'))
    return
  try {
    const result = await rpc.invoke('process.kill', { pid: row.processId, entireTree: tree })
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    await load()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function openFolder(row: ProcessRow) {
  try {
    const result = await rpc.invoke('process.openFolder', { pid: row.processId })
    if (!result.ok) ElMessage.warning(result.message)
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

onMounted(() => {
  void load()
  timer = window.setInterval(() => void load(), 1500)
})

onBeforeUnmount(() => {
  if (timer) window.clearInterval(timer)
})
</script>

<template>
  <ToolPage
    title="进程监控"
    description="实时 CPU / 工作集、线程与句柄数；支持搜索、排序、结束进程 / 进程树与定位目录。"
    test-id="tool-processes"
  >
    <el-card shadow="never" class="tool-card">
      <div class="toolbar">
        <el-input v-model="query" placeholder="搜索进程名 / PID / 路径" style="width: 260px" clearable />
        <el-select v-model="sort" style="width: 130px" @change="load">
          <el-option value="cpu" label="按 CPU" />
          <el-option value="memory" label="按内存" />
          <el-option value="name" label="按名称" />
        </el-select>
        <el-button :type="paused ? 'warning' : 'default'" @click="paused = !paused">
          {{ paused ? '继续刷新' : '暂停刷新' }}
        </el-button>
        <el-button :loading="loading" @click="load">刷新</el-button>
        <span class="field-hint">
          共 {{ processCount }} 个进程 · 内存 {{ totalMemory }} · 更新于 {{ timestamp }}
          <template v-if="message"> · {{ message }}</template>
        </span>
      </div>
    </el-card>

    <el-card shadow="never" class="tool-card">
      <el-table :data="filtered" size="small" height="520">
        <el-table-column prop="displayName" label="进程" width="180" sortable show-overflow-tooltip />
        <el-table-column prop="processId" label="PID" width="80" sortable />
        <el-table-column prop="cpuText" label="CPU" width="90" sortable />
        <el-table-column prop="memoryText" label="工作集" width="100" sortable />
        <el-table-column prop="privateMemoryText" label="私有内存" width="100" />
        <el-table-column prop="threadCount" label="线程" width="70" />
        <el-table-column prop="handleCount" label="句柄" width="70" />
        <el-table-column prop="pathText" label="路径" min-width="240" show-overflow-tooltip />
        <el-table-column prop="startTimeText" label="启动时间" width="150" />
        <el-table-column label="操作" width="230" fixed="right">
          <template #default="{ row }">
            <el-button size="small" text type="danger" @click="kill(row, false)">结束</el-button>
            <el-button size="small" text type="danger" @click="kill(row, true)">结束树</el-button>
            <el-button size="small" text :disabled="!row.path" @click="openFolder(row)">目录</el-button>
          </template>
        </el-table-column>
      </el-table>
    </el-card>
  </ToolPage>
</template>

<style scoped>
.tool-card {
  border-radius: var(--radius);
  margin-bottom: 12px;
}

.toolbar {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
}

.field-hint {
  margin-left: auto;
  color: var(--text-muted);
  font-size: 12px;
}
</style>
