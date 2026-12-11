<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { ElMessage } from 'element-plus'
import ToolPage from '@/components/tools/ToolPage.vue'
import { rpc } from '@/bridge/rpc'
import type { DiskCleanResult, DiskScanResult } from '@/bridge/contracts'
import { confirmAction, formatBytes } from '@/utils/tools'

const scan = ref<DiskScanResult | null>(null)
const selected = ref<string[]>([])
const scanning = ref(false)
const cleaning = ref(false)
const progress = ref(0)
const status = ref('点击「扫描 C 盘」开始检查')
const warnings = ref<string[]>([])
const unsubscribers: Array<() => void> = []

const targets = computed(() => scan.value?.targets ?? [])
const drive = computed(() => scan.value?.drive)
const selectedBytes = computed(() =>
  targets.value.filter((target) => selected.value.includes(target.id))
    .reduce((sum, target) => sum + target.sizeBytes, 0),
)
const selectedFiles = computed(() =>
  targets.value.filter((target) => selected.value.includes(target.id))
    .reduce((sum, target) => sum + target.fileCount, 0),
)

async function startScan() {
  if (scanning.value || cleaning.value) return
  scanning.value = true
  progress.value = 0
  status.value = '正在扫描临时文件与缓存…'
  warnings.value = []
  try {
    const result = await rpc.invoke('disk.scan')
    if (!result.ok) {
      scanning.value = false
      status.value = result.message
    }
  } catch (error) {
    scanning.value = false
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function startClean() {
  if (cleaning.value || scanning.value) return
  if (selected.value.length === 0) {
    ElMessage.warning('请先勾选要清理的项目')
    return
  }
  if (selectedBytes.value <= 0 && selectedFiles.value <= 0) {
    ElMessage.info('所选项目没有可清理的内容')
    return
  }

  const includesRecycleBin = targets.value.some(
    (target) => selected.value.includes(target.id) && target.id === 'recycle-bin',
  )
  const needsAdmin = targets.value.some(
    (target) => selected.value.includes(target.id) && target.requiresAdmin,
  )
  const message =
    `即将清理 ${selected.value.length} 项，预计释放 ${formatBytes(selectedBytes.value)}。\n` +
    (includesRecycleBin ? 'C 盘回收站会被清空，删除后无法恢复。\n' : '') +
    (needsAdmin ? '其中包含需要管理员权限的系统目录，普通权限下会被跳过。\n' : '') +
    '临时文件与缓存删除后无法恢复，确定继续吗？'
  if (!await confirmAction(message, '清理 C 盘'))
    return

  cleaning.value = true
  progress.value = 0
  status.value = '正在清理…'
  try {
    const result = await rpc.invoke('disk.clean', {
      ids: selected.value,
      totalBytes: selectedBytes.value,
      totalFiles: selectedFiles.value,
    })
    if (!result.ok) {
      cleaning.value = false
      status.value = result.message
    }
  } catch (error) {
    cleaning.value = false
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

function selectAll() {
  selected.value = targets.value.filter((target) => target.exists && (target.sizeBytes > 0 || target.fileCount > 0)).map((target) => target.id)
}

function clearSelection() {
  selected.value = []
}

function onScanDone(result: DiskScanResult) {
  scanning.value = false
  if (!result.ok) {
    status.value = result.message ?? '扫描失败'
    return
  }

  scan.value = result
  warnings.value = result.warnings ?? []
  selected.value = (result.targets ?? [])
    .filter((target) => target.defaultSelected)
    .map((target) => target.id)
  status.value = `扫描完成 · ${formatBytes(result.totalBytes)} · ${result.totalFiles ?? 0} 个文件`
}

function onCleanDone(result: DiskCleanResult) {
  cleaning.value = false
  if (!result.ok) {
    status.value = result.message ?? '清理失败'
    return
  }
  status.value = result.canceled
    ? '清理已取消'
    : `清理完成 · 释放 ${formatBytes(result.freedBytes)} · 删除 ${result.deletedFiles ?? 0} 个文件`
  ElMessage.success(status.value)
  void startScan()
}

onMounted(() => {
  unsubscribers.push(
    rpc.on('disk.scan.done', onScanDone),
    rpc.on('disk.progress', (item) => {
      progress.value = item.percent
      status.value = `${item.target} · ${item.processedFiles}/${item.totalFiles} 个文件 · ${item.percent.toFixed(0)}%`
    }),
    rpc.on('disk.clean.done', onCleanDone),
  )
  void startScan()
})

onBeforeUnmount(() => {
  for (const unsubscribe of unsubscribers)
    unsubscribe()
})
</script>

<template>
  <ToolPage
    title="C 盘清理"
    description="扫描固定的临时目录、系统缓存、浏览器缓存与回收站，按勾选清理。不会跟随符号链接，并跳过程序自身目录。"
    test-id="tool-disk-cleaner"
  >
    <el-card shadow="never" class="tool-card">
      <div class="drive-row">
        <div class="drive-copy">
          <div class="drive-title">
            C 盘
            <el-tag v-if="scan" size="small" effect="plain" :type="scan.elevated ? 'success' : 'info'">
              {{ scan.elevated ? '管理员权限' : '普通权限' }}
            </el-tag>
          </div>
          <div class="field-hint">
            <template v-if="drive">
              已用 {{ formatBytes(drive.usedBytes) }} / 共 {{ formatBytes(drive.totalBytes) }} ·
              可用 {{ formatBytes(drive.freeBytes) }}
            </template>
            <template v-else>容量读取中…</template>
          </div>
          <el-progress
            v-if="drive"
            :percentage="Math.round(drive.usedPercent)"
            :stroke-width="8"
            class="drive-progress"
          />
        </div>
        <div class="actions">
          <el-button type="primary" :loading="scanning" :disabled="cleaning" data-testid="disk-scan" @click="startScan">
            扫描 C 盘
          </el-button>
          <el-button :disabled="scanning" @click="selectAll">全选</el-button>
          <el-button :disabled="scanning" @click="clearSelection">全不选</el-button>
          <el-button type="danger" :loading="cleaning" :disabled="scanning" data-testid="disk-clean" @click="startClean">
            清理选中（{{ selected.length }} 项 / {{ formatBytes(selectedBytes) }}）
          </el-button>
        </div>
      </div>
      <div class="status">{{ status }}</div>
      <el-progress v-if="cleaning" :percentage="Math.round(progress)" :stroke-width="6" class="clean-progress" />
      <el-alert
        v-if="warnings.length > 0"
        type="warning"
        :closable="false"
        show-icon
        :title="`扫描提示：${warnings.slice(0, 3).join('；')}`"
        class="warnings"
      />
    </el-card>

    <el-card shadow="never" class="tool-card">
      <template #header><span>清理项</span></template>
      <el-checkbox-group v-model="selected" class="target-list">
        <div v-for="target in targets" :key="target.id" class="target-row">
          <el-checkbox :value="target.id" class="target-check">
            <span class="target-name">{{ target.name }}</span>
          </el-checkbox>
          <div class="target-desc">
            {{ target.description }}
            <span class="field-hint">
              {{ target.category }} ·
              {{ target.exists ? formatBytes(target.sizeBytes) : '不存在' }} ·
              {{ target.fileCount }} 个文件
              <template v-if="target.requiresAdmin"> · 需管理员</template>
            </span>
          </div>
        </div>
      </el-checkbox-group>
      <div v-if="targets.length === 0" class="empty">正在扫描或暂无可清理项</div>
    </el-card>
  </ToolPage>
</template>

<style scoped>
.tool-card {
  border-radius: var(--radius);
}

.drive-row {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 20px;
}

.drive-copy {
  flex: 1;
  min-width: 0;
}

.drive-title {
  display: flex;
  align-items: center;
  gap: 8px;
  font-size: 16px;
  font-weight: 650;
}

.drive-progress {
  margin-top: 10px;
  max-width: 520px;
}

.actions {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  justify-content: flex-end;
}

.status {
  margin-top: 12px;
  color: var(--text-muted);
  font-size: 12px;
}

.clean-progress {
  margin-top: 8px;
  max-width: 620px;
}

.warnings {
  margin-top: 10px;
}

.target-list {
  display: flex;
  flex-direction: column;
  gap: 12px;
}

.target-row {
  display: flex;
  align-items: flex-start;
  gap: 10px;
}

.target-check {
  min-width: 190px;
}

.target-name {
  font-weight: 600;
}

.target-desc {
  flex: 1;
  color: var(--text-secondary);
  font-size: 12px;
  line-height: 1.7;
}

.field-hint {
  color: var(--text-muted);
  font-size: 12px;
}

.empty {
  padding: 24px;
  color: var(--text-muted);
  text-align: center;
}
</style>
