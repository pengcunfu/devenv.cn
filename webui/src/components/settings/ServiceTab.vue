<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, reactive } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { rpc } from '@/bridge/rpc'
import type { ComponentStatus, SigXorServiceStatus } from '@/bridge/contracts'
import { useSigXorSettingsStore } from '@/stores/sigxorSettings'

const sigxor = useSigXorSettingsStore()
const status = computed<SigXorServiceStatus | null>(() => sigxor.status)
const progress = reactive<Record<string, { percent: number; message: string }>>({})
const busy = reactive<Record<string, boolean>>({})

let timer: number | undefined
const unsubscribers: Array<() => void> = []

onMounted(async () => {
  await sigxor.loadStatus()
  timer = window.setInterval(() => void sigxor.loadStatus(), 2500)

  unsubscribers.push(
    rpc.on('sigxor.component.progress', (payload) => {
      progress[payload.id] = { percent: payload.percent, message: payload.message }
    }),
    rpc.on('sigxor.component.done', (payload) => {
      progress[payload.id] = { percent: payload.ok ? 100 : 0, message: payload.message }
      busy[payload.id] = false
      ElMessage[payload.ok ? 'success' : 'warning'](payload.message)
      void sigxor.loadStatus()
    }),
    rpc.on('sigxor.model.progress', (payload) => {
      progress[`model:${payload.kind}`] = { percent: payload.percent, message: payload.message }
    }),
    rpc.on('sigxor.model.done', (payload) => {
      progress[`model:${payload.kind}`] = { percent: payload.ok ? 100 : 0, message: payload.message }
      busy[`model:${payload.kind}`] = false
      ElMessage[payload.ok ? 'success' : 'warning'](payload.message)
      void sigxor.loadStatus()
    }),
  )
})

onBeforeUnmount(() => {
  if (timer) window.clearInterval(timer)
  for (const unsubscribe of unsubscribers)
    unsubscribe()
})

function formatBytes(bytes?: number) {
  if (!bytes || bytes <= 0) return '0 B'
  const units = ['B', 'KB', 'MB', 'GB']
  let size = bytes
  let unit = 0
  while (size >= 1024 && unit < units.length - 1) {
    size /= 1024
    unit++
  }
  return `${size.toFixed(1)} ${units[unit]}`
}

function percentFor(key: string) {
  const value = progress[key]?.percent ?? 0
  return value < 0 ? 0 : Math.min(100, value)
}

function messageFor(key: string) {
  return progress[key]?.message ?? ''
}

async function confirm(message: string) {
  try {
    await ElMessageBox.confirm(message, '燧岚开发盒子', {
      type: 'warning',
      confirmButtonText: '确定',
      cancelButtonText: '取消',
    })
    return true
  } catch {
    return false
  }
}

async function installComponent(component: ComponentStatus) {
  if (busy[component.id]) return
  busy[component.id] = true
  try {
    const result = await rpc.invoke('sigxor.component.install', { id: component.id })
    if (!result.ok) {
      ElMessage.warning(result.message)
      busy[component.id] = false
    }
  } catch (error) {
    busy[component.id] = false
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function removeComponent(component: ComponentStatus) {
  if (!await confirm(`删除 ${component.name} 组件？下次使用需要重新下载（约 ${formatBytes(component.approximateBytes)}）。`))
    return
  busy[component.id] = true
  try {
    const result = await rpc.invoke('sigxor.component.remove', { id: component.id })
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    await sigxor.loadStatus()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  } finally {
    busy[component.id] = false
  }
}

async function openComponentFolder(component: ComponentStatus) {
  try {
    const result = await rpc.invoke('sigxor.component.openFolder', { id: component.id })
    if (!result.ok) ElMessage.warning(result.message)
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function startVoice() {
  try {
    const result = await rpc.invoke('sigxor.voice.start')
    result.ok ? ElMessage.info(result.message) : ElMessage.warning(result.message)
    await sigxor.loadStatus()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function stopVoice() {
  try {
    const result = await rpc.invoke('sigxor.voice.stop')
    result.ok ? ElMessage.info(result.message) : ElMessage.warning(result.message)
    await sigxor.loadStatus()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function downloadModel(kind: 'speech' | 'ocr') {
  const key = `model:${kind}`
  if (busy[key]) return
  busy[key] = true
  try {
    const result = await rpc.invoke('sigxor.model.download', { kind })
    if (!result.ok) {
      ElMessage.warning(result.message)
      busy[key] = false
    }
  } catch (error) {
    busy[key] = false
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function deleteModel(kind: 'speech' | 'ocr') {
  const label = kind === 'speech' ? 'SenseVoice 模型' : 'OCR 模型'
  if (!await confirm(`删除已下载的 ${label}？下次使用需要重新下载。`))
    return
  const key = `model:${kind}`
  busy[key] = true
  try {
    const result = await rpc.invoke('sigxor.model.delete', { kind })
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    await sigxor.loadStatus()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  } finally {
    busy[key] = false
  }
}

async function openModelFolder(kind: 'speech' | 'ocr') {
  try {
    const result = await rpc.invoke('sigxor.model.openFolder', { kind })
    if (!result.ok) ElMessage.warning(result.message)
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function migrateModels() {
  if (busy.migrate) return
  busy.migrate = true
  try {
    const result = await rpc.invoke('sigxor.models.migrate')
    if (!result.ok) {
      ElMessage.warning(result.message)
      busy.migrate = false
    }
  } catch (error) {
    busy.migrate = false
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}
</script>

<template>
  <div class="settings-tab" data-testid="settings-service-tab">
    <el-alert
      v-if="!status"
      type="info"
      :closable="false"
      show-icon
      title="正在读取服务与模型状态…"
    />

    <el-alert
      v-else-if="!status.available"
      type="warning"
      :closable="false"
      show-icon
      title="SigXor 模块未初始化（自检模式）"
      description="正常启动（--webui）时会加载语音、OCR 与预览服务。"
    />

    <template v-else>
      <el-card shadow="never" class="settings-card">
        <template #header>
          <div class="card-header">
            <span>语音服务</span>
            <el-tag :type="status.voiceRunning ? 'success' : 'info'" effect="plain">
              {{ status.voiceRunning ? '运行中' : '未运行' }}
            </el-tag>
          </div>
        </template>
        <div class="service-row">
          <div class="service-copy">
            <div class="service-title">{{ status.voiceStatus }}</div>
            <div class="field-hint">
              语音引擎：{{ status.voiceInstalled ? '已安装' : '未安装' }}；
              模型：{{ status.speechInstalled ? '已安装' : '未下载' }}；
              快捷键：{{ status.shortcutHint }}
            </div>
          </div>
          <div class="actions">
            <el-button
              type="primary"
              :disabled="!status.voiceInstalled || !status.speechInstalled || status.voiceRunning || status.voiceProcessing"
              @click="startVoice"
            >
              启动服务
            </el-button>
            <el-button :disabled="!status.voiceRunning && !status.voiceProcessing" @click="stopVoice">
              停止服务
            </el-button>
          </div>
        </div>
      </el-card>

      <el-card shadow="never" class="settings-card">
        <template #header><span>模型</span></template>

        <div class="model-row">
          <div class="service-copy">
            <div class="service-title">SenseVoice 语音模型</div>
            <div class="field-hint">
              {{ status.speechStatus }} · {{ formatBytes(status.speechSize) }}
              <span v-if="status.speechLegacy">（复用旧版目录）</span>
            </div>
            <el-progress
              v-if="messageFor('model:speech')"
              :percentage="percentFor('model:speech')"
              :stroke-width="6"
              class="progress"
            />
            <div v-if="messageFor('model:speech')" class="field-hint">{{ messageFor('model:speech') }}</div>
          </div>
          <div class="actions">
            <el-button
              type="primary"
              :loading="busy['model:speech']"
              :disabled="status.speechInstalled || busy['model:speech']"
              @click="downloadModel('speech')"
            >
              下载
            </el-button>
            <el-button
              :disabled="!status.speechInstalled || status.speechLegacy || busy['model:speech']"
              @click="deleteModel('speech')"
            >
              删除
            </el-button>
            <el-button @click="openModelFolder('speech')">打开目录</el-button>
          </div>
        </div>

        <el-divider />

        <div class="model-row">
          <div class="service-copy">
            <div class="service-title">OCR 模型</div>
            <div class="field-hint">
              {{ status.ocrStatus }} · {{ formatBytes(status.ocrSize) }}
              <span v-if="status.ocrLegacy">（复用旧版目录）</span>
            </div>
            <el-progress
              v-if="messageFor('model:ocr')"
              :percentage="percentFor('model:ocr')"
              :stroke-width="6"
              class="progress"
            />
            <div v-if="messageFor('model:ocr')" class="field-hint">{{ messageFor('model:ocr') }}</div>
          </div>
          <div class="actions">
            <el-button
              type="primary"
              :loading="busy['model:ocr']"
              :disabled="!status.ocrEngineInstalled || status.ocrReady || busy['model:ocr']"
              @click="downloadModel('ocr')"
            >
              下载
            </el-button>
            <el-button
              :disabled="!status.ocrReady || status.ocrLegacy || busy['model:ocr']"
              @click="deleteModel('ocr')"
            >
              删除
            </el-button>
            <el-button @click="openModelFolder('ocr')">打开目录</el-button>
          </div>
        </div>

        <el-divider />

        <div class="model-row">
          <div class="service-copy">
            <div class="service-title">旧版模型迁移</div>
            <div class="field-hint">
              从旧版 SigXor 数据目录迁移语音与 OCR 模型；已迁移或没有旧目录时不会重复执行。
            </div>
            <el-progress
              v-if="messageFor('model:migrate')"
              :percentage="percentFor('model:migrate')"
              :stroke-width="6"
              class="progress"
            />
            <div v-if="messageFor('model:migrate')" class="field-hint">{{ messageFor('model:migrate') }}</div>
          </div>
          <div class="actions">
            <el-button
              :loading="busy.migrate"
              :disabled="busy.migrate || (!status.speechLegacy && !status.ocrLegacy)"
              @click="migrateModels"
            >
              迁移旧版模型
            </el-button>
          </div>
        </div>
      </el-card>

      <el-card shadow="never" class="settings-card">
        <template #header><span>可选组件</span></template>
        <div
          v-for="component in status.components"
          :key="component.id"
          class="component-row"
        >
          <div class="service-copy">
            <div class="service-title">
              {{ component.name }}
              <el-tag
                size="small"
                effect="plain"
                :type="component.installed ? 'success' : 'info'"
                class="component-tag"
              >
                {{ component.installed ? `已安装${component.version ? ` v${component.version}` : ''}` : '未安装' }}
              </el-tag>
            </div>
            <div class="field-hint">
              {{ component.installed ? '组件已就绪' : `按需下载，约 ${formatBytes(component.approximateBytes)}` }}
            </div>
            <el-progress
              v-if="messageFor(component.id)"
              :percentage="percentFor(component.id)"
              :stroke-width="6"
              class="progress"
            />
            <div v-if="messageFor(component.id)" class="field-hint">{{ messageFor(component.id) }}</div>
          </div>
          <div class="actions">
            <el-button
              type="primary"
              :loading="busy[component.id]"
              :disabled="component.installed || busy[component.id]"
              @click="installComponent(component)"
            >
              安装
            </el-button>
            <el-button
              :disabled="!component.installed || busy[component.id]"
              @click="removeComponent(component)"
            >
              删除
            </el-button>
            <el-button @click="openComponentFolder(component)">打开目录</el-button>
          </div>
        </div>
      </el-card>
    </template>
  </div>
</template>

<style scoped>
.settings-tab {
  display: flex;
  flex-direction: column;
  gap: 14px;
}

.settings-card {
  border-radius: var(--radius);
}

.card-header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  font-weight: 600;
}

.service-row,
.model-row,
.component-row {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 20px;
}

.component-row + .component-row {
  margin-top: 14px;
  padding-top: 14px;
  border-top: 1px dashed var(--border);
}

.service-copy {
  min-width: 0;
  flex: 1;
}

.service-title {
  display: flex;
  align-items: center;
  gap: 8px;
  font-weight: 600;
}

.component-tag {
  font-weight: 400;
}

.actions {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  justify-content: flex-end;
}

.field-hint {
  margin-top: 4px;
  color: var(--text-muted);
  font-size: 12px;
  line-height: 1.6;
}

.progress {
  margin-top: 8px;
  max-width: 420px;
}
</style>
