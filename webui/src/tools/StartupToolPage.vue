<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { ElMessage } from 'element-plus'
import ToolPage from '@/components/tools/ToolPage.vue'
import { rpc } from '@/bridge/rpc'
import type { StartupEntry } from '@/bridge/contracts'
import { confirmAction } from '@/utils/tools'

const entries = ref<StartupEntry[]>([])
const loading = ref(false)
const name = ref('')
const command = ref('')
const message = ref('')

async function load() {
  loading.value = true
  try {
    entries.value = await rpc.invoke('startup.get')
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  } finally {
    loading.value = false
  }
}

async function add() {
  if (!name.value.trim() || !command.value.trim()) {
    message.value = '需要名称与命令'
    return
  }
  try {
    const result = await rpc.invoke('startup.add', { name: name.value, command: command.value })
    message.value = result.message
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    if (result.ok) {
      name.value = ''
      command.value = ''
    }
    await load()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function remove(entry: StartupEntry) {
  if (!await confirmAction(`删除启动项「${entry.name}」？`))
    return
  try {
    const result = await rpc.invoke('startup.delete', { id: entry.id })
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    await load()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

onMounted(load)
</script>

<template>
  <ToolPage
    title="启动项管理"
    description="查看当前用户 Run 注册表与启动文件夹中的启动项，支持添加与删除。"
    test-id="tool-startup"
  >
    <el-card shadow="never" class="tool-card">
      <div class="add-row">
        <el-input v-model="name" placeholder="名称（注册表值名）" style="width: 220px" />
        <el-input v-model="command" placeholder="命令或可执行文件路径" />
        <el-button type="primary" data-testid="startup-add" @click="add">添加</el-button>
        <el-button :loading="loading" @click="load">刷新</el-button>
        <span v-if="message" class="status">{{ message }}</span>
      </div>
    </el-card>

    <el-card shadow="never" class="tool-card">
      <template #header><span>启动项（{{ entries.length }}）</span></template>
      <el-table :data="entries" size="small" height="440">
        <el-table-column prop="name" label="名称" width="180" show-overflow-tooltip />
        <el-table-column prop="command" label="命令" min-width="260" show-overflow-tooltip />
        <el-table-column prop="location" label="位置" width="100" />
        <el-table-column label="文件状态" width="110">
          <template #default="{ row }">
            <el-tag
              size="small"
              effect="plain"
              :type="row.fileExists === true ? 'success' : row.fileExists === false ? 'danger' : 'info'"
            >
              {{ row.fileStatusText }}
            </el-tag>
          </template>
        </el-table-column>
        <el-table-column prop="publisher" label="发布者" width="140" show-overflow-tooltip />
        <el-table-column label="操作" width="90" fixed="right">
          <template #default="{ row }">
            <el-button size="small" type="danger" text @click="remove(row)">删除</el-button>
          </template>
        </el-table-column>
      </el-table>
    </el-card>
  </ToolPage>
</template>

<style scoped>
.tool-card {
  border-radius: var(--radius);
}

.add-row {
  display: flex;
  align-items: center;
  gap: 8px;
}

.status {
  color: var(--text-muted);
  font-size: 12px;
}
</style>
