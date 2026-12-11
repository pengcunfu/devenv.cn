<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { ElMessage } from 'element-plus'
import ToolPage from '@/components/tools/ToolPage.vue'
import { rpc } from '@/bridge/rpc'
import type { ServiceRow, ServiceSnapshot } from '@/bridge/contracts'
import { confirmAction } from '@/utils/tools'

const rows = ref<ServiceRow[]>([])
const query = ref('')
const statusFilter = ref('all')
const sort = ref('display')
const paused = ref(false)
const loading = ref(false)
const acting = ref(false)
const message = ref('')
const timestamp = ref('—')
const isElevated = ref(false)
const selected = ref<ServiceRow | null>(null)
const startupMode = ref(0)
const detailVisible = ref(false)
let timer: number | undefined

const startupOptions = [
  { value: 0, label: '自动' },
  { value: 1, label: '自动（延迟启动）' },
  { value: 2, label: '手动' },
  { value: 3, label: '禁用' },
]

const filtered = computed(() => {
  const text = query.value.trim().toLowerCase()
  let list = rows.value
  if (text) {
    list = list.filter((row) =>
      row.displayName.toLowerCase().includes(text)
      || row.serviceName.toLowerCase().includes(text)
      || row.description.toLowerCase().includes(text),
    )
  }
  if (statusFilter.value === 'running') list = list.filter((row) => row.isRunning)
  if (statusFilter.value === 'stopped') list = list.filter((row) => row.isStopped)

  return [...list].sort((a, b) => {
    if (sort.value === 'name') return a.serviceName.localeCompare(b.serviceName)
    if (sort.value === 'status') return a.statusRank - b.statusRank
    return a.displayName.localeCompare(b.displayName)
  })
})

const canStart = computed(() => !acting.value && selected.value?.isStopped === true)
const canStop = computed(() => !acting.value && selected.value?.canStop === true && selected.value?.isRunningOrPaused === true)
const canRestart = computed(() => !acting.value && selected.value?.canStop === true && selected.value?.isRunning === true)
const canPause = computed(() => !acting.value && selected.value?.canPauseAndContinue === true && selected.value?.isRunning === true)
const canContinue = computed(() => !acting.value && selected.value?.canPauseAndContinue === true && selected.value?.isPaused === true)

async function load() {
  if (loading.value || paused.value) return
  loading.value = true
  try {
    const snapshot: ServiceSnapshot = await rpc.invoke('service.snapshot')
    rows.value = snapshot.services
    timestamp.value = new Date(snapshot.timestamp).toLocaleTimeString()
    isElevated.value = snapshot.isElevated
    message.value = snapshot.statusHint ?? ''
    if (selected.value) {
      selected.value = rows.value.find((row) => row.serviceName === selected.value?.serviceName) ?? null
    }
  } catch (error) {
    message.value = error instanceof Error ? error.message : String(error)
  } finally {
    loading.value = false
  }
}

function selectRow(row: ServiceRow) {
  selected.value = row
  const map: Record<string, number> = {
    '自动': 0,
    '自动（延迟启动）': 1,
    '手动': 2,
    '禁用': 3,
  }
  startupMode.value = map[row.startTypeText] ?? 0
}

async function action(method: 'service.start' | 'service.stop' | 'service.restart' | 'service.pause' | 'service.continue') {
  if (!selected.value) return
  acting.value = true
  try {
    const result = await rpc.invoke(method, { name: selected.value.serviceName })
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    await load()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  } finally {
    acting.value = false
  }
}

async function applyStartup() {
  if (!selected.value) return
  acting.value = true
  try {
    const result = await rpc.invoke('service.setStartup', {
      name: selected.value.serviceName,
      mode: startupMode.value,
    })
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    await load()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  } finally {
    acting.value = false
  }
}

async function restartElevated() {
  if (!await confirmAction(`将以${isElevated.value ? '降权' : '管理员'}身份重启燧岚开发盒子，当前窗口会关闭。是否继续？`, '重启'))
    return
  try {
    const result = await rpc.invoke('service.restartElevated', { asAdmin: !isElevated.value })
    if (!result.ok) ElMessage.warning(result.message)
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

function showDetail(row: ServiceRow) {
  selectRow(row)
  detailVisible.value = true
}

onMounted(() => {
  void load()
  timer = window.setInterval(() => void load(), 3000)
})

onBeforeUnmount(() => {
  if (timer) window.clearInterval(timer)
})
</script>

<template>
  <ToolPage
    title="服务监控"
    description="枚举 Windows 服务，支持启停、重启、暂停/继续、修改启动类型与查看依赖。"
    test-id="tool-services"
  >
    <el-card shadow="never" class="tool-card">
      <div class="toolbar">
        <el-input v-model="query" placeholder="搜索显示名 / 服务名 / 描述" style="width: 260px" clearable />
        <el-select v-model="statusFilter" style="width: 130px">
          <el-option value="all" label="全部状态" />
          <el-option value="running" label="运行中" />
          <el-option value="stopped" label="已停止" />
        </el-select>
        <el-select v-model="sort" style="width: 130px">
          <el-option value="display" label="按显示名" />
          <el-option value="name" label="按服务名" />
          <el-option value="status" label="按状态" />
        </el-select>
        <el-button :type="paused ? 'warning' : 'default'" @click="paused = !paused">
          {{ paused ? '继续刷新' : '暂停刷新' }}
        </el-button>
        <el-button :loading="loading" @click="load">刷新</el-button>
        <el-tag size="small" effect="plain" :type="isElevated ? 'success' : 'info'">
          {{ isElevated ? '管理员模式' : '普通权限' }}
        </el-tag>
        <el-button size="small" text @click="restartElevated">{{ isElevated ? '降权重启' : '管理员重启' }}</el-button>
      </div>
      <div class="field-hint">
        更新于 {{ timestamp }} · 共 {{ rows.length }} 个服务 · 运行 {{ rows.filter(r => r.isRunning).length }} · 停止 {{ rows.filter(r => r.isStopped).length }}
        <template v-if="message"> · {{ message }}</template>
      </div>
    </el-card>

    <el-card shadow="never" class="tool-card">
      <div class="actions">
        <el-button :disabled="!selected || !canStart" :loading="acting" @click="action('service.start')">启动</el-button>
        <el-button :disabled="!selected || !canStop" :loading="acting" @click="action('service.stop')">停止</el-button>
        <el-button :disabled="!selected || !canRestart" :loading="acting" @click="action('service.restart')">重启</el-button>
        <el-button :disabled="!selected || !canPause" :loading="acting" @click="action('service.pause')">暂停</el-button>
        <el-button :disabled="!selected || !canContinue" :loading="acting" @click="action('service.continue')">继续</el-button>
        <el-select v-model="startupMode" style="width: 190px" :disabled="!selected">
          <el-option v-for="item in startupOptions" :key="item.value" :value="item.value" :label="item.label" />
        </el-select>
        <el-button :disabled="!selected" :loading="acting" @click="applyStartup">修改启动类型</el-button>
        <span class="field-hint">{{ selected ? selected.displayName : '先选择一行' }}</span>
      </div>

      <el-table
        :data="filtered"
        size="small"
        height="480"
        highlight-current-row
        @current-change="(row: ServiceRow | null) => row && selectRow(row)"
      >
        <el-table-column prop="displayName" label="显示名" width="220" show-overflow-tooltip />
        <el-table-column prop="serviceName" label="服务名" width="180" show-overflow-tooltip />
        <el-table-column label="状态" width="100">
          <template #default="{ row }">
            <el-tag size="small" effect="plain" :type="row.isRunning ? 'success' : row.isPaused ? 'warning' : 'info'">
              {{ row.statusText }}
            </el-tag>
          </template>
        </el-table-column>
        <el-table-column prop="startTypeText" label="启动类型" width="150" />
        <el-table-column prop="logOnAsText" label="登录身份" width="140" show-overflow-tooltip />
        <el-table-column prop="description" label="描述" min-width="220" show-overflow-tooltip />
        <el-table-column label="操作" width="90" fixed="right">
          <template #default="{ row }">
            <el-button size="small" text @click="showDetail(row)">详情</el-button>
          </template>
        </el-table-column>
      </el-table>
    </el-card>

    <el-drawer v-model="detailVisible" title="服务详情" size="520px">
      <template v-if="selected">
        <el-descriptions :column="1" border size="small">
          <el-descriptions-item label="显示名">{{ selected.displayName }}</el-descriptions-item>
          <el-descriptions-item label="服务名">{{ selected.serviceName }}</el-descriptions-item>
          <el-descriptions-item label="状态">{{ selected.statusText }}</el-descriptions-item>
          <el-descriptions-item label="启动类型">{{ selected.startTypeText }}</el-descriptions-item>
          <el-descriptions-item label="类型">{{ selected.serviceTypeText }}</el-descriptions-item>
          <el-descriptions-item label="登录身份">{{ selected.logOnAsText }}</el-descriptions-item>
          <el-descriptions-item label="可执行文件">{{ selected.executablePath || '—' }}</el-descriptions-item>
          <el-descriptions-item label="ImagePath">{{ selected.imagePathText }}</el-descriptions-item>
          <el-descriptions-item label="依赖">{{ selected.dependenciesDisplayText }}</el-descriptions-item>
          <el-descriptions-item label="被依赖">{{ selected.dependentsDisplayText }}</el-descriptions-item>
          <el-descriptions-item label="描述">{{ selected.description || '—' }}</el-descriptions-item>
        </el-descriptions>
      </template>
    </el-drawer>
  </ToolPage>
</template>

<style scoped>
.tool-card {
  border-radius: var(--radius);
  margin-bottom: 12px;
}

.toolbar,
.actions {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
}

.actions {
  margin-bottom: 12px;
}

.field-hint {
  color: var(--text-muted);
  font-size: 12px;
}
</style>
