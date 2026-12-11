<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { ElMessage } from 'element-plus'
import ToolPage from '@/components/tools/ToolPage.vue'
import { rpc } from '@/bridge/rpc'
import type {
  FileLockScanResult,
  LockedProcessInfo,
  ShredResult,
} from '@/bridge/contracts'
import { confirmAction, formatBytes } from '@/utils/tools'

const activeTab = ref<'unlock' | 'shred'>('unlock')

// 解除占用
const lockPath = ref('')
const lockMessage = ref('')
const scanning = ref(false)
const scan = ref<FileLockScanResult | null>(null)
const processes = computed(() => scan.value?.processes ?? [])

// 文件粉碎
const shredPaths = ref<string[]>([])
const shredInput = ref('')
const passIndex = ref(1)
const shredding = ref(false)
const shredPercent = ref(0)
const shredStatus = ref('')
const shredMessage = ref('')
const passOptions = [
  { index: 0, label: '1 遍（快速）', passes: 1 },
  { index: 1, label: '3 遍（推荐）', passes: 3 },
  { index: 2, label: '7 遍（严格）', passes: 7 },
]
const passCount = computed(() => passOptions[passIndex.value]?.passes ?? 3)

const unsubscribers: Array<() => void> = []

async function pickLockFile() {
  try {
    const result = await rpc.invoke('dialog.pickFiles', { filter: '所有文件|*.*' })
    if (result.paths.length > 0)
      lockPath.value = result.paths[0]
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function pickLockFolder() {
  try {
    const result = await rpc.invoke('dialog.pickFolder')
    if (result.path) lockPath.value = result.path
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function scanLocks() {
  if (!lockPath.value.trim()) {
    lockMessage.value = '请先选择文件或文件夹'
    return
  }
  scanning.value = true
  scan.value = null
  lockMessage.value = '正在检测占用…'
  try {
    const result = await rpc.invoke('filetools.scan', { path: lockPath.value })
    if (!result.ok) {
      scanning.value = false
      lockMessage.value = result.message
    }
  } catch (error) {
    scanning.value = false
    lockMessage.value = error instanceof Error ? error.message : String(error)
  }
}

function onScanDone(result: FileLockScanResult) {
  scanning.value = false
  scan.value = result
  lockMessage.value = result.ok
    ? (result.processes.length === 0
        ? '未发现占用该路径的进程'
        : `发现 ${result.processes.length} 个进程正在占用${result.truncated ? '（文件夹内文件过多，已截断）' : ''}${result.elevated ? '' : '；当前为普通权限，部分系统进程可能无法结束'}`)
    : result.message
}

async function endProcess(process: LockedProcessInfo) {
  if (!process.canEnd) {
    ElMessage.warning(process.isCritical ? '关键系统进程不允许结束' : '不能结束当前程序自身')
    return
  }
  if (!await confirmAction(`确定结束进程「${process.name}」(PID ${process.processId}) 吗？未保存的数据可能丢失。`, '结束进程'))
    return
  try {
    const result = await rpc.invoke('filetools.endProcess', { processId: process.processId, entireTree: false })
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    await scanLocks()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function endAll() {
  const targets = processes.value.filter((process) => process.canEnd)
  if (targets.length === 0) {
    ElMessage.info('没有可结束的进程')
    return
  }
  if (!await confirmAction(`确定结束列表中的 ${targets.length} 个进程吗？未保存的数据可能丢失。`, '全部结束'))
    return

  let succeeded = 0
  for (const process of targets) {
    try {
      const result = await rpc.invoke('filetools.endProcess', { processId: process.processId, entireTree: false })
      if (result.ok) succeeded++
    } catch {
      // 单个进程失败不阻断其余
    }
  }
  ElMessage.success(`已结束 ${succeeded}/${targets.length} 个进程`)
  await scanLocks()
}

async function addShredFiles() {
  try {
    const result = await rpc.invoke('dialog.pickFiles', { filter: '所有文件|*.*' })
    if (result.paths.length > 0) {
      shredPaths.value = [...new Set([...shredPaths.value, ...result.paths])]
      shredMessage.value = `已添加 ${result.paths.length} 项`
    }
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function addShredFolder() {
  try {
    const result = await rpc.invoke('dialog.pickFolder')
    if (result.path) {
      shredPaths.value = [...new Set([...shredPaths.value, result.path])]
      shredMessage.value = '已添加文件夹'
    }
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

function addShredInput() {
  const value = shredInput.value.trim()
  if (!value) return
  shredPaths.value = [...new Set([...shredPaths.value, value])]
  shredInput.value = ''
}

function removeShredPath(path: string) {
  shredPaths.value = shredPaths.value.filter((item) => item !== path)
}

async function startShred() {
  if (shredding.value) return
  if (shredPaths.value.length === 0) {
    ElMessage.warning('请先添加要粉碎的文件或文件夹')
    return
  }
  const hasFolder = shredPaths.value.some((path) => !/\.[^\\/]+$/.test(path))
  if (!await confirmAction(
    `即将粉碎 ${shredPaths.value.length} 项。\n\n将用随机数据覆盖文件 ${passCount.value} 遍后删除，操作不可恢复。` +
    (hasFolder ? '文件夹内的所有文件都会一并处理。' : '') +
    '\n\n确定继续吗？',
    '粉碎',
  ))
    return

  shredding.value = true
  shredPercent.value = 0
  shredStatus.value = '准备中…'
  shredMessage.value = ''
  try {
    const result = await rpc.invoke('filetools.shred', {
      paths: shredPaths.value,
      passes: passCount.value,
    })
    if (!result.ok) {
      shredding.value = false
      shredMessage.value = result.message
    }
  } catch (error) {
    shredding.value = false
    shredMessage.value = error instanceof Error ? error.message : String(error)
  }
}

async function cancelShred() {
  try {
    await rpc.invoke('filetools.shred.cancel')
    shredStatus.value = '正在取消…'
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

function onShredDone(result: ShredResult) {
  shredding.value = false
  if (!result.ok && result.message) {
    shredMessage.value = result.message
    return
  }

  const removed = result.removedDirectories > 0 ? `，删除 ${result.removedDirectories} 个目录` : ''
  if (result.canceled) {
    shredMessage.value = `已取消：${result.shreddedFiles} 个文件已粉碎${removed}，其余保留。`
  } else if (result.fatalError) {
    shredMessage.value = result.fatalError
  } else if (result.ok) {
    shredMessage.value = `完成：粉碎 ${result.shreddedFiles} 个文件${removed}，覆盖 ${formatBytes(result.overwrittenBytes)}。`
    shredPaths.value = []
    shredStatus.value = '完成'
    shredPercent.value = 100
  } else {
    shredMessage.value = `完成 ${result.shreddedFiles}/${result.totalFiles} 个文件${removed}，${result.failedFiles} 个失败。`
    shredPaths.value = shredPaths.value.filter((path) => !result.failures.some((failure) => failure.path === path))
  }
}

onMounted(() => {
  unsubscribers.push(
    rpc.on('filetools.scan.done', onScanDone),
    rpc.on('filetools.shred.progress', (item) => {
      shredPercent.value = item.percent
      const name = item.currentPath.split(/[\\/]/).pop() ?? ''
      shredStatus.value = `${item.fileIndex}/${item.fileCount} · 第 ${item.pass}/${item.passes} 遍 · ${item.percent.toFixed(0)}%${name ? ` · ${name}` : ''}`
    }),
    rpc.on('filetools.shred.done', onShredDone),
  )
})

onBeforeUnmount(() => {
  for (const unsubscribe of unsubscribers)
    unsubscribe()
})
</script>

<template>
  <ToolPage
    title="文件解锁与粉碎"
    description="用 Restart Manager 找出占用文件的进程并结束；或用随机数据多遍覆盖后删除文件。"
    test-id="tool-file-tools"
  >
    <el-tabs v-model="activeTab">
      <el-tab-pane label="解除占用" name="unlock">
        <el-card shadow="never" class="tool-card">
          <div class="path-row">
            <el-input v-model="lockPath" placeholder="文件或文件夹路径" />
            <el-button @click="pickLockFile">选择文件</el-button>
            <el-button @click="pickLockFolder">选择文件夹</el-button>
            <el-button type="primary" :loading="scanning" data-testid="unlock-scan" @click="scanLocks">检测占用</el-button>
            <el-button :disabled="processes.filter(p => p.canEnd).length === 0" @click="endAll">全部结束</el-button>
          </div>
          <div class="status-row">
            <span class="status">{{ lockMessage }}</span>
            <el-tag v-if="scan" size="small" effect="plain" :type="scan.elevated ? 'success' : 'info'">
              {{ scan.elevated ? '管理员权限' : '普通权限' }}
            </el-tag>
          </div>
          <el-alert
            v-if="scan && scan.warnings.length > 0"
            type="warning"
            :closable="false"
            show-icon
            :title="`检测提示：${scan.warnings.slice(0, 3).join('；')}`"
            class="warnings"
          />
        </el-card>

        <el-card shadow="never" class="tool-card">
          <template #header><span>占用进程（{{ processes.length }}）</span></template>
          <el-table :data="processes" size="small" height="360">
            <el-table-column prop="name" label="进程" width="180" show-overflow-tooltip />
            <el-table-column prop="processId" label="PID" width="80" />
            <el-table-column prop="appTypeText" label="类型" width="110" />
            <el-table-column prop="pathText" label="路径" min-width="260" show-overflow-tooltip />
            <el-table-column label="状态" width="130">
              <template #default="{ row }">
                <el-tag v-if="row.isCritical" size="small" type="danger" effect="plain">关键进程</el-tag>
                <el-tag v-else-if="row.isCurrentProcess" size="small" type="warning" effect="plain">当前程序</el-tag>
                <el-tag v-else size="small" type="info" effect="plain">{{ row.isService ? '服务' : '可结束' }}</el-tag>
              </template>
            </el-table-column>
            <el-table-column label="操作" width="110" fixed="right">
              <template #default="{ row }">
                <el-button size="small" type="danger" text :disabled="!row.canEnd" @click="endProcess(row)">结束进程</el-button>
              </template>
            </el-table-column>
          </el-table>
        </el-card>
      </el-tab-pane>

      <el-tab-pane label="文件粉碎" name="shred">
        <el-card shadow="never" class="tool-card">
          <div class="path-row">
            <el-input v-model="shredInput" placeholder="手动输入文件或文件夹路径" @keyup.enter="addShredInput" />
            <el-button @click="addShredInput">添加路径</el-button>
            <el-button @click="addShredFiles">添加文件</el-button>
            <el-button @click="addShredFolder">添加文件夹</el-button>
            <el-button :disabled="shredding" @click="shredPaths = []; shredMessage = ''">清空</el-button>
          </div>

          <div class="shred-options">
            <span class="field-hint">覆盖遍数</span>
            <el-select v-model="passIndex" style="width: 170px" :disabled="shredding">
              <el-option v-for="item in passOptions" :key="item.index" :value="item.index" :label="item.label" />
            </el-select>
            <el-button type="danger" :loading="shredding" :disabled="shredPaths.length === 0" data-testid="shred-start" @click="startShred">
              开始粉碎（{{ shredPaths.length }} 项 / {{ passCount }} 遍）
            </el-button>
            <el-button v-if="shredding" @click="cancelShred">取消</el-button>
            <span class="status">{{ shredMessage }}</span>
          </div>

          <el-progress v-if="shredding || shredPercent > 0" :percentage="Math.round(shredPercent)" :stroke-width="8" class="shred-progress" />
          <div v-if="shredStatus" class="field-hint">{{ shredStatus }}</div>
        </el-card>

        <el-card shadow="never" class="tool-card">
          <template #header><span>待粉碎列表（{{ shredPaths.length }}）</span></template>
          <div v-for="path in shredPaths" :key="path" class="shred-item">
            <code>{{ path }}</code>
            <el-button size="small" text type="danger" :disabled="shredding" @click="removeShredPath(path)">移除</el-button>
          </div>
          <div v-if="shredPaths.length === 0" class="empty">尚未添加文件或文件夹</div>
        </el-card>
      </el-tab-pane>
    </el-tabs>
  </ToolPage>
</template>

<style scoped>
.tool-card {
  border-radius: var(--radius);
  margin-bottom: 12px;
}

.path-row {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}

.status-row {
  display: flex;
  align-items: center;
  gap: 10px;
  margin-top: 10px;
}

.status {
  color: var(--text-muted);
  font-size: 12px;
}

.warnings {
  margin-top: 10px;
}

.shred-options {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 10px;
  margin-top: 12px;
}

.field-hint {
  color: var(--text-muted);
  font-size: 12px;
}

.shred-progress {
  margin-top: 10px;
  max-width: 640px;
}

.shred-item {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  padding: 6px 0;
  border-bottom: 1px dashed var(--border);
}

.shred-item code {
  overflow-wrap: anywhere;
  color: var(--text-secondary);
  font-family: var(--font-mono);
  font-size: 12px;
}

.empty {
  padding: 24px;
  color: var(--text-muted);
  text-align: center;
}
</style>
