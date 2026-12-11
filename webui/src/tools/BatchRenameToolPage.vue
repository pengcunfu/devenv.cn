<script setup lang="ts">
import { reactive, ref } from 'vue'
import { ElMessage } from 'element-plus'
import ToolPage from '@/components/tools/ToolPage.vue'
import { rpc } from '@/bridge/rpc'
import type { BatchRenameItem, BatchRenameOptions } from '@/bridge/contracts'
import { confirmAction } from '@/utils/tools'

const folder = ref('')
const items = ref<BatchRenameItem[]>([])
const summary = ref('选择一个文件夹后点击「预览」')
const message = ref('')
const busy = ref(false)

const options = reactive<BatchRenameOptions>({
  prefix: '',
  suffix: '',
  find: '',
  replace: '',
  useNumbering: false,
  startNumber: 1,
  step: 1,
  numberWidth: 2,
  numberSeparator: '_',
  includeExtension: false,
  caseMode: 0,
})

const caseModes = [
  { value: 0, label: '保持原样' },
  { value: 1, label: '全部大写' },
  { value: 2, label: '全部小写' },
]

async function pickFolder() {
  try {
    const result = await rpc.invoke('dialog.pickFolder')
    if (result.path) {
      folder.value = result.path
      await preview()
    }
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function preview() {
  if (!folder.value) {
    summary.value = '请选择要重命名文件的文件夹'
    return
  }
  busy.value = true
  try {
    const result = await rpc.invoke('batchrename.preview', { folder: folder.value, options })
    items.value = result.items
    summary.value = result.totalCount === 0
      ? '该文件夹内没有文件'
      : `共 ${result.totalCount} 个文件 · 将重命名 ${result.changedCount} 个${result.errorCount > 0 ? ` · ${result.errorCount} 个有冲突` : ''}`
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  } finally {
    busy.value = false
  }
}

async function apply() {
  const changed = items.value.filter((item) => item.changed && !item.error).length
  if (changed === 0) {
    ElMessage.info('没有需要重命名的文件')
    return
  }
  if (!await confirmAction(`确定重命名 ${changed} 个文件吗？此操作会直接修改磁盘上的文件名。`, '批量重命名'))
    return

  busy.value = true
  try {
    const result = await rpc.invoke('batchrename.apply', { folder: folder.value, items: items.value })
    message.value = result.message
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    if (result.ok) {
      items.value = []
      summary.value = result.message
    }
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <ToolPage
    title="批量重命名"
    description="只处理指定文件夹顶层的文件（不递归）。先预览并校验非法字符、重名与目标文件冲突，确认后落盘。"
    test-id="tool-batch-rename"
  >
    <el-card shadow="never" class="tool-card">
      <div class="folder-row">
        <el-input v-model="folder" placeholder="文件夹路径" />
        <el-button @click="pickFolder">选择文件夹</el-button>
        <el-button type="primary" :loading="busy" data-testid="rename-preview" @click="preview">预览</el-button>
      </div>

      <el-form label-width="110px" label-position="left" class="rename-form">
        <div class="form-grid">
          <el-form-item label="前缀"><el-input v-model="options.prefix" /></el-form-item>
          <el-form-item label="后缀"><el-input v-model="options.suffix" /></el-form-item>
          <el-form-item label="查找"><el-input v-model="options.find" /></el-form-item>
          <el-form-item label="替换为"><el-input v-model="options.replace" /></el-form-item>
          <el-form-item label="大小写">
            <el-select v-model="options.caseMode" style="width: 100%">
              <el-option v-for="item in caseModes" :key="item.value" :value="item.value" :label="item.label" />
            </el-select>
          </el-form-item>
          <el-form-item label="包含扩展名">
            <el-switch v-model="options.includeExtension" />
          </el-form-item>
        </div>

        <el-divider />
        <div class="number-row">
          <el-checkbox v-model="options.useNumbering">添加序号</el-checkbox>
          <el-input-number v-model="options.startNumber" :min="0" :max="999999" controls-position="right" />
          <span class="field-hint">起始</span>
          <el-input-number v-model="options.step" :min="1" :max="9999" controls-position="right" />
          <span class="field-hint">步长</span>
          <el-input-number v-model="options.numberWidth" :min="1" :max="10" controls-position="right" />
          <span class="field-hint">位数</span>
          <el-input v-model="options.numberSeparator" style="width: 80px" />
          <span class="field-hint">分隔符</span>
        </div>
      </el-form>

      <div class="actions">
        <el-button type="primary" :loading="busy" :disabled="items.length === 0" data-testid="rename-apply" @click="apply">
          执行重命名
        </el-button>
        <span class="status">{{ summary }}</span>
        <span v-if="message" class="status">{{ message }}</span>
      </div>
    </el-card>

    <el-card shadow="never" class="tool-card">
      <template #header><span>预览（{{ items.length }}）</span></template>
      <el-table :data="items" size="small" height="420">
        <el-table-column prop="originalName" label="原文件名" min-width="220" show-overflow-tooltip />
        <el-table-column prop="newName" label="新文件名" min-width="220" show-overflow-tooltip />
        <el-table-column label="状态" width="160">
          <template #default="{ row }">
            <el-tag size="small" effect="plain" :type="row.error ? 'danger' : row.changed ? 'success' : 'info'">
              {{ row.statusText }}
            </el-tag>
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

.folder-row {
  display: flex;
  gap: 8px;
  margin-bottom: 14px;
}

.rename-form {
  margin-top: 4px;
}

.form-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 0 18px;
}

.number-row {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
}

.field-hint {
  color: var(--text-muted);
  font-size: 12px;
}

.actions {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 12px;
  margin-top: 12px;
}

.status {
  color: var(--text-muted);
  font-size: 12px;
}

@media (max-width: 900px) {
  .form-grid {
    grid-template-columns: 1fr;
  }
}
</style>
