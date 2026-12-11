<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { ElMessage } from 'element-plus'
import ToolPage from '@/components/tools/ToolPage.vue'
import { rpc } from '@/bridge/rpc'
import type { HostsView } from '@/bridge/contracts'
import { confirmAction } from '@/utils/tools'

const hosts = ref<HostsView | null>(null)
const text = ref('')
const message = ref('')
const loading = ref(false)
const saving = ref(false)

async function load() {
  loading.value = true
  try {
    hosts.value = await rpc.invoke('hosts.get')
    text.value = hosts.value.text
    message.value = hosts.value.canWrite ? '可写' : '只读（需要管理员权限）'
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  } finally {
    loading.value = false
  }
}

async function save() {
  saving.value = true
  try {
    const result = await rpc.invoke('hosts.save', { text: text.value })
    message.value = result.message
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    if (result.ok && hosts.value)
      hosts.value.canWrite = true
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  } finally {
    saving.value = false
  }
}

async function restartElevated() {
  if (!await confirmAction('将以管理员身份重启燧岚开发盒子，当前窗口会关闭。是否继续？'))
    return
  try {
    const result = await rpc.invoke('app.restartElevated')
    if (!result.ok) ElMessage.warning(result.message)
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

onMounted(load)
</script>

<template>
  <ToolPage
    title="Hosts 文件编辑器"
    description="编辑系统 hosts 解析记录。写入系统目录需要管理员权限。"
    test-id="tool-hosts"
  >
    <el-card shadow="never" class="tool-card">
      <div class="path-row">
        <el-input :model-value="hosts?.path ?? ''" readonly />
        <el-tag :type="hosts?.canWrite ? 'success' : 'warning'" effect="plain">
          {{ hosts?.canWrite ? '可写' : '只读' }}
        </el-tag>
      </div>

      <el-alert
        v-if="hosts && !hosts.canWrite"
        type="warning"
        :closable="false"
        show-icon
        title="当前没有管理员权限，保存会失败。可以以管理员身份重启后再编辑。"
        class="admin-alert"
      />

      <el-input
        v-model="text"
        type="textarea"
        :autosize="{ minRows: 18, maxRows: 32 }"
        class="code-area"
        data-testid="hosts-text"
        spellcheck="false"
      />

      <div class="actions">
        <el-button type="primary" :loading="saving" data-testid="hosts-save" @click="save">保存</el-button>
        <el-button :loading="loading" @click="load">重新读取</el-button>
        <el-button v-if="hosts && !hosts.canWrite" type="warning" @click="restartElevated">
          以管理员身份重启
        </el-button>
        <span class="status">{{ message }}</span>
      </div>
    </el-card>
  </ToolPage>
</template>

<style scoped>
.tool-card {
  border-radius: var(--radius);
}

.path-row {
  display: flex;
  align-items: center;
  gap: 10px;
  margin-bottom: 12px;
}

.admin-alert {
  margin-bottom: 12px;
}

.code-area :deep(textarea) {
  font-family: var(--font-mono);
  font-size: 13px;
  line-height: 1.6;
}

.actions {
  display: flex;
  align-items: center;
  gap: 8px;
  margin-top: 12px;
}

.status {
  color: var(--text-muted);
  font-size: 12px;
}
</style>
