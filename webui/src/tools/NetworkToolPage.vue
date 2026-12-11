<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { ElMessage } from 'element-plus'
import ToolPage from '@/components/tools/ToolPage.vue'
import { rpc } from '@/bridge/rpc'
import type {
  NetworkProcess,
  NetworkSnapshot,
  PortProcessDetail,
  PortRow,
  SpeedTestStatus,
} from '@/bridge/contracts'
import { confirmAction } from '@/utils/tools'

const props = defineProps<{ mode?: 'traffic' | 'ports' | 'speed' }>()

const activeTab = ref<'traffic' | 'ports' | 'speed'>(props.mode ?? 'traffic')
const traffic = ref<NetworkSnapshot | null>(null)
const ports = ref<PortRow[]>([])
const portQuery = ref('')
const speed = ref<SpeedTestStatus | null>(null)
const loading = ref(false)
const message = ref('')
const selectedProcess = ref<NetworkProcess | null>(null)
const connectionsVisible = ref(false)
const portDetail = ref<PortProcessDetail | null>(null)
const portDetailVisible = ref(false)
let timer: number | undefined

const title = computed(() => activeTab.value === 'ports' ? '端口管理' : activeTab.value === 'speed' ? '网络测速' : '网络监控')
const testId = computed(() => `tool-${activeTab.value === 'traffic' ? 'network' : activeTab.value}`)
const filteredPorts = computed(() => {
  const text = portQuery.value.trim().toLowerCase()
  if (!text) return ports.value
  return ports.value.filter((row) =>
    row.processName.toLowerCase().includes(text)
    || String(row.processId).includes(text)
    || row.localEndpoint.toLowerCase().includes(text)
    || row.remoteEndpoint.toLowerCase().includes(text)
    || row.state.toLowerCase().includes(text),
  )
})

async function loadTraffic() {
  try {
    traffic.value = await rpc.invoke('network.snapshot', { sortByTraffic: true })
  } catch (error) {
    message.value = error instanceof Error ? error.message : String(error)
  }
}

async function loadPorts() {
  try {
    ports.value = await rpc.invoke('network.ports')
  } catch (error) {
    message.value = error instanceof Error ? error.message : String(error)
  }
}

async function loadSpeed() {
  try {
    speed.value = await rpc.invoke('network.speedStatus')
  } catch (error) {
    message.value = error instanceof Error ? error.message : String(error)
  }
}

function stopTimer() {
  if (timer) window.clearInterval(timer)
  timer = undefined
}

function startTimer() {
  stopTimer()
  if (activeTab.value === 'traffic') {
    void loadTraffic()
    timer = window.setInterval(() => void loadTraffic(), 1500)
  } else if (activeTab.value === 'ports') {
    void loadPorts()
    timer = window.setInterval(() => void loadPorts(), 2500)
  } else {
    void loadSpeed()
    timer = window.setInterval(() => void loadSpeed(), 700)
  }
}

watch(activeTab, () => {
  message.value = ''
  startTimer()
})

watch(() => props.mode, (value) => {
  if (value) activeTab.value = value
})

function showConnections(process: NetworkProcess) {
  selectedProcess.value = process
  connectionsVisible.value = true
}

async function killPort(row: PortRow) {
  if (!await confirmAction(`结束占用 ${row.localEndpoint} 的进程「${row.processName || row.processId}」？`, '结束进程'))
    return
  try {
    const result = await rpc.invoke('network.killPort', { pid: row.processId })
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    await loadPorts()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function showPortDetail(row: PortRow) {
  try {
    portDetail.value = await rpc.invoke('network.portDetail', { row })
    portDetailVisible.value = true
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function startSpeed() {
  try {
    const result = await rpc.invoke('network.speedStart')
    result.ok ? ElMessage.info(result.message) : ElMessage.warning(result.message)
    await loadSpeed()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function cancelSpeed() {
  try {
    await rpc.invoke('network.speedCancel')
    await loadSpeed()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

onMounted(startTimer)
onBeforeUnmount(stopTimer)
</script>

<template>
  <ToolPage
    :title="title"
    description="按进程查看 TCP/UDP 连接与上下行速率；端口管理可定位并结束占用进程；测速使用 Cloudflare 服务器。"
    :test-id="testId"
  >
    <el-card shadow="never" class="tool-card">
      <el-tabs v-model="activeTab">
        <el-tab-pane label="流量监控" name="traffic">
          <div data-testid="tool-network">
            <div class="summary">
              <div class="summary-item"><span>连接数</span><strong>{{ traffic?.totalConnections ?? 0 }}</strong></div>
              <div class="summary-item"><span>总下载</span><strong>{{ traffic?.totalDownloadText ?? '0 B/s' }}</strong></div>
              <div class="summary-item"><span>总上传</span><strong>{{ traffic?.totalUploadText ?? '0 B/s' }}</strong></div>
              <div class="summary-item"><span>权限</span><strong>{{ traffic?.isElevated ? '管理员' : '普通' }}</strong></div>
              <div class="summary-item"><span>更新</span><strong>{{ traffic ? new Date(traffic.timestamp).toLocaleTimeString() : '—' }}</strong></div>
            </div>
            <el-table :data="traffic?.processes ?? []" size="small" height="480" @row-click="showConnections">
              <el-table-column prop="displayName" label="进程" width="180" show-overflow-tooltip />
              <el-table-column prop="processId" label="PID" width="80" />
              <el-table-column prop="connectionCount" label="连接数" width="90" />
              <el-table-column prop="downloadRateText" label="下载" width="110" />
              <el-table-column prop="uploadRateText" label="上传" width="110" />
              <el-table-column prop="executablePath" label="路径" min-width="280" show-overflow-tooltip />
            </el-table>
            <div v-if="message" class="field-hint">{{ message }}</div>
          </div>
        </el-tab-pane>

        <el-tab-pane label="端口管理" name="ports">
          <div data-testid="tool-ports">
            <div class="toolbar">
              <el-input v-model="portQuery" placeholder="搜索进程 / PID / 端口 / 状态" style="width: 300px" clearable />
              <el-button :loading="loading" @click="loadPorts">刷新</el-button>
              <span class="field-hint">共 {{ filteredPorts.length }} / {{ ports.length }} 条连接</span>
            </div>
            <el-table :data="filteredPorts" size="small" height="500">
              <el-table-column prop="protocol" label="协议" width="70" />
              <el-table-column prop="localEndpoint" label="本地" width="180" show-overflow-tooltip />
              <el-table-column prop="remoteEndpoint" label="远端" width="180" show-overflow-tooltip />
              <el-table-column prop="state" label="状态" width="110" />
              <el-table-column prop="processName" label="进程" width="150" show-overflow-tooltip />
              <el-table-column prop="processId" label="PID" width="80" />
              <el-table-column label="操作" width="170" fixed="right">
                <template #default="{ row }">
                  <el-button size="small" text @click="showPortDetail(row)">详情</el-button>
                  <el-button size="small" text type="danger" @click="killPort(row)">结束进程</el-button>
                </template>
              </el-table-column>
            </el-table>
          </div>
        </el-tab-pane>

        <el-tab-pane label="网络测速" name="speed">
          <div data-testid="tool-speed" class="speed-panel">
            <div class="actions">
              <el-button type="primary" :loading="speed?.running" :disabled="speed?.running" @click="startSpeed">开始测速</el-button>
              <el-button :disabled="!speed?.running" @click="cancelSpeed">取消</el-button>
              <span class="field-hint">
                {{ speed?.running ? '测速进行中，请勿关闭窗口' : '测量延迟、抖动、下载与上传速度' }}
              </span>
            </div>

            <el-progress
              v-if="speed?.progress"
              :percentage="Math.round(speed.progress.overallPercent)"
              :stroke-width="10"
              class="speed-progress"
            />
            <div v-if="speed?.progress" class="field-hint">
              {{ speed.progress.phase }} · {{ speed.progress.currentSpeedText }}
              <template v-if="speed.progress.message"> · {{ speed.progress.message }}</template>
            </div>

            <div v-if="speed?.result" class="speed-results">
              <div class="speed-card"><span>下载</span><strong>{{ speed.result.downloadText }}</strong></div>
              <div class="speed-card"><span>上传</span><strong>{{ speed.result.uploadText }}</strong></div>
              <div class="speed-card"><span>延迟</span><strong>{{ speed.result.pingText }}</strong></div>
              <div class="speed-card"><span>抖动</span><strong>{{ speed.result.jitterText }}</strong></div>
              <div class="speed-card"><span>服务器</span><strong>{{ speed.result.serverName }}</strong></div>
              <div class="speed-card"><span>用时</span><strong>{{ speed.result.durationText }}</strong></div>
            </div>
            <el-alert v-if="speed?.error" type="error" :title="speed.error" show-icon :closable="false" class="speed-error" />
          </div>
        </el-tab-pane>
      </el-tabs>
    </el-card>

    <el-dialog v-model="connectionsVisible" title="连接详情" width="760px">
      <template v-if="selectedProcess">
        <div class="field-hint">{{ selectedProcess.displayName }} (PID {{ selectedProcess.processId }})</div>
        <el-table :data="selectedProcess.connections" size="small" height="360" class="connection-table">
          <el-table-column prop="protocol" label="协议" width="70" />
          <el-table-column prop="localEndpoint" label="本地" width="180" show-overflow-tooltip />
          <el-table-column prop="remoteEndpoint" label="远端" width="180" show-overflow-tooltip />
          <el-table-column prop="state" label="状态" width="110" />
          <el-table-column prop="downloadRateText" label="下载" width="100" />
          <el-table-column prop="uploadRateText" label="上传" width="100" />
        </el-table>
      </template>
    </el-dialog>

    <el-dialog v-model="portDetailVisible" title="进程详情" width="640px">
      <template v-if="portDetail">
        <el-descriptions :column="1" border size="small">
          <el-descriptions-item label="进程">{{ portDetail.name }} (PID {{ portDetail.pid }})</el-descriptions-item>
          <el-descriptions-item label="路径">{{ portDetail.exePath || '—' }}</el-descriptions-item>
          <el-descriptions-item label="连接">{{ portDetail.protocol }} {{ portDetail.localEndpoint }} ↔ {{ portDetail.remoteEndpoint || '—' }}</el-descriptions-item>
          <el-descriptions-item label="CPU / 内存">{{ portDetail.cpuUsage }} / {{ portDetail.workingSet }}</el-descriptions-item>
          <el-descriptions-item label="线程 / 句柄">{{ portDetail.threadCount }} / {{ portDetail.handleCount }}</el-descriptions-item>
          <el-descriptions-item label="命令行">{{ portDetail.commandLine || '—' }}</el-descriptions-item>
          <el-descriptions-item v-if="portDetail.errorMessage" label="错误">{{ portDetail.errorMessage }}</el-descriptions-item>
        </el-descriptions>
      </template>
    </el-dialog>
  </ToolPage>
</template>

<style scoped>
.tool-card {
  border-radius: var(--radius);
}

.summary {
  display: grid;
  grid-template-columns: repeat(5, minmax(0, 1fr));
  gap: 10px;
  margin-bottom: 12px;
}

.summary-item,
.speed-card {
  display: flex;
  flex-direction: column;
  gap: 4px;
  padding: 12px 14px;
  border: 1px solid var(--border);
  border-radius: var(--radius-sm);
  background: var(--surface-alt);
}

.summary-item span,
.speed-card span {
  color: var(--text-muted);
  font-size: 12px;
}

.summary-item strong,
.speed-card strong {
  font-size: 16px;
  font-weight: 650;
}

.toolbar,
.actions {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
  margin-bottom: 12px;
}

.field-hint {
  color: var(--text-muted);
  font-size: 12px;
}

.speed-results {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 10px;
  margin-top: 16px;
}

.speed-progress {
  max-width: 640px;
  margin-top: 12px;
}

.speed-error {
  margin-top: 12px;
}

.connection-table {
  margin-top: 10px;
}

@media (max-width: 1000px) {
  .summary {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }

  .speed-results {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }
}
</style>
