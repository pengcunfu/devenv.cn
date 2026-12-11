<script setup lang="ts">
import { onBeforeUnmount, onMounted, reactive, ref } from 'vue'
import { ElMessage } from 'element-plus'
import { rpc } from '@/bridge/rpc'
import type { DevServiceConfig, DevServiceItem } from '@/bridge/contracts'
import { confirmAction } from '@/utils/tools'

const items = ref<DevServiceItem[]>([])
const loading = ref(false)
const acting = ref('')
const message = ref('')
let timer: number | undefined

const editorVisible = ref(false)
const editing = ref(false)
const form = reactive<DevServiceConfig>({
  id: '',
  name: '',
  workingDirectory: '',
  startCommand: '',
  stopCommand: '',
  processName: '',
})

const logVisible = ref(false)
const logId = ref('')
const logTitle = ref('')
const logText = ref('')
let logTimer: number | undefined

async function load() {
  loading.value = true
  try {
    items.value = await rpc.invoke('devenv.list')
  } catch (error) {
    message.value = error instanceof Error ? error.message : String(error)
  } finally {
    loading.value = false
  }
}

function openAdd() {
  editing.value = false
  form.id = crypto.randomUUID()
  form.name = ''
  form.workingDirectory = ''
  form.startCommand = ''
  form.stopCommand = ''
  form.processName = ''
  editorVisible.value = true
}

async function openEdit(item: DevServiceItem) {
  try {
    const config = await rpc.invoke('devenv.getConfig', { id: item.id })
    if (!config) {
      ElMessage.warning('找不到服务配置')
      return
    }
    editing.value = true
    Object.assign(form, config)
    editorVisible.value = true
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function save() {
  if (!form.name.trim() || !form.startCommand.trim()) {
    ElMessage.warning('请填写服务名称与启动命令')
    return
  }
  try {
    const result = await rpc.invoke('devenv.save', { config: { ...form } })
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    if (result.ok) {
      editorVisible.value = false
      await load()
    }
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function startOrStop(item: DevServiceItem) {
  acting.value = item.id
  try {
    const result = await rpc.invoke(item.running ? 'devenv.stop' : 'devenv.start', { id: item.id })
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    await load()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  } finally {
    acting.value = ''
  }
}

async function remove(item: DevServiceItem) {
  if (!await confirmAction(`移除服务「${item.name}」？日志文件也会删除。`))
    return
  try {
    const result = await rpc.invoke('devenv.remove', { id: item.id })
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    await load()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function openLog(item: DevServiceItem) {
  logId.value = item.id
  logTitle.value = `${item.name} · 运行日志`
  logText.value = ''
  logVisible.value = true
  await refreshLog(item.id)
  if (logTimer) window.clearInterval(logTimer)
  logTimer = window.setInterval(() => void refreshLog(item.id), 1000)
}

async function refreshLog(id: string) {
  try {
    const result = await rpc.invoke('devenv.log', { id })
    logText.value = result.text
  } catch {
    // 日志读取失败时保留上一份
  }
}

async function clearLog() {
  if (!logVisible.value || !logId.value) return
  try {
    await rpc.invoke('devenv.clearLog', { id: logId.value })
    logText.value = ''
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function openLogsDirectory() {
  try {
    const result = await rpc.invoke('devenv.openLogs')
    if (!result.ok) ElMessage.warning(result.message)
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

onMounted(() => {
  void load()
  timer = window.setInterval(() => void load(), 3000)
})

function closeLog() {
  if (logTimer) {
    window.clearInterval(logTimer)
    logTimer = undefined
  }
  logId.value = ''
}

onBeforeUnmount(() => {
  if (timer) window.clearInterval(timer)
  closeLog()
})
</script>

<template>
  <section class="devenv-workspace" data-testid="devenv-workspace">
    <header class="page-header">
      <div>
        <h1>开发环境</h1>
        <p>管理用户自定义的后台服务；启动命令走 cmd /c，日志实时写入文档目录。</p>
      </div>
      <div class="actions">
        <el-button type="primary" @click="openAdd">添加服务</el-button>
        <el-button :loading="loading" @click="load">刷新</el-button>
        <el-button @click="openLogsDirectory">日志目录</el-button>
      </div>
    </header>

    <el-alert v-if="message" type="warning" :title="message" show-icon :closable="false" />

    <el-card shadow="never" class="tool-card">
      <el-table :data="items" size="small" height="460">
        <el-table-column prop="name" label="服务" width="180" show-overflow-tooltip />
        <el-table-column label="状态" width="100">
          <template #default="{ row }">
            <el-tag size="small" effect="plain" :type="row.running ? 'success' : 'info'">{{ row.statusText }}</el-tag>
          </template>
        </el-table-column>
        <el-table-column prop="workingDirectory" label="工作目录" min-width="220" show-overflow-tooltip />
        <el-table-column prop="startCommand" label="启动命令" min-width="220" show-overflow-tooltip />
        <el-table-column prop="processName" label="进程名" width="120" />
        <el-table-column label="操作" width="280" fixed="right">
          <template #default="{ row }">
            <el-button
              size="small"
              :type="row.running ? 'warning' : 'success'"
              :loading="acting === row.id"
              :disabled="row.running ? !row.canStop : !row.canStart"
              @click="startOrStop(row)"
            >
              {{ row.running ? '停止' : '启动' }}
            </el-button>
            <el-button size="small" text @click="openLog(row)">日志</el-button>
            <el-button size="small" text @click="openEdit(row)">编辑</el-button>
            <el-button size="small" text type="danger" :disabled="row.running" @click="remove(row)">移除</el-button>
          </template>
        </el-table-column>
      </el-table>
    </el-card>

    <el-dialog v-model="editorVisible" :title="editing ? '编辑服务' : '添加服务'" width="640px">
      <el-form label-width="120px" label-position="left">
        <el-form-item label="服务名称"><el-input v-model="form.name" /></el-form-item>
        <el-form-item label="工作目录"><el-input v-model="form.workingDirectory" placeholder="留空使用当前目录" /></el-form-item>
        <el-form-item label="启动命令"><el-input v-model="form.startCommand" placeholder="npm run dev / start.bat / xxx.exe -arg" /></el-form-item>
        <el-form-item label="停止命令"><el-input v-model="form.stopCommand" placeholder="可选，优雅停止命令" /></el-form-item>
        <el-form-item label="进程名"><el-input v-model="form.processName" placeholder="可选，不含 .exe" /></el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="editorVisible = false">取消</el-button>
        <el-button type="primary" @click="save">保存</el-button>
      </template>
    </el-dialog>

    <el-dialog v-model="logVisible" :title="logTitle" width="820px" @closed="closeLog">
      <el-input :model-value="logText" type="textarea" :autosize="{ minRows: 16, maxRows: 26 }" class="log-area" readonly />
      <template #footer>
        <el-button @click="clearLog">清空日志</el-button>
        <el-button @click="logVisible = false">关闭</el-button>
      </template>
    </el-dialog>
  </section>
</template>

<style scoped>
.devenv-workspace {
  display: flex;
  flex-direction: column;
  gap: 14px;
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
  flex-wrap: wrap;
  gap: 8px;
}

.tool-card {
  border-radius: var(--radius);
}

.log-area :deep(textarea) {
  font-family: var(--font-mono);
  font-size: 12px;
  line-height: 1.6;
}
</style>
