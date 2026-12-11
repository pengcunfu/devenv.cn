<script setup lang="ts">
import { ref } from 'vue'
import { ElMessage } from 'element-plus'
import ToolPage from '@/components/tools/ToolPage.vue'
import { rpc } from '@/bridge/rpc'
import { copyText } from '@/utils/tools'

const mode = ref<'file' | 'text'>('file')
const path = ref('')
const text = ref('')
const algorithm = ref('SHA256')
const result = ref('')
const message = ref('')
const busy = ref(false)
const algorithms = ['MD5', 'SHA1', 'SHA256', 'SHA384', 'SHA512']

async function pickFile() {
  try {
    const picked = await rpc.invoke('dialog.pickFiles', { filter: '所有文件|*.*' })
    if (picked.paths.length > 0)
      path.value = picked.paths[0]
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function calculate() {
  busy.value = true
  try {
    const response = await rpc.invoke('hash.calculate', {
      algorithm: algorithm.value,
      path: mode.value === 'file' ? path.value : undefined,
      text: mode.value === 'text' ? text.value : undefined,
    })
    if (response.ok) {
      result.value = response.hash ?? ''
      message.value = `${response.algorithm ?? algorithm.value} · ${Math.round(response.elapsedMs)} ms${response.fileSize ? ` · ${response.fileSize} 字节` : ''}`
    } else {
      result.value = ''
      message.value = response.message
    }
  } catch (error) {
    message.value = error instanceof Error ? error.message : String(error)
    ElMessage.error(message.value)
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <ToolPage
    title="文件哈希计算器"
    description="计算文件或文本的 MD5 / SHA1 / SHA256 / SHA384 / SHA512 校验值。"
    test-id="tool-hash"
  >
    <el-card shadow="never" class="tool-card">
      <el-radio-group v-model="mode" class="mode">
        <el-radio-button value="file">文件</el-radio-button>
        <el-radio-button value="text">文本</el-radio-button>
      </el-radio-group>

      <div v-if="mode === 'file'" class="file-row">
        <el-input v-model="path" placeholder="选择或输入文件路径" readonly />
        <el-button @click="pickFile">选择文件</el-button>
      </div>
      <el-input
        v-else
        v-model="text"
        type="textarea"
        :autosize="{ minRows: 6, maxRows: 14 }"
        class="code-area"
        placeholder="输入要计算哈希的文本"
        spellcheck="false"
      />

      <div class="actions">
        <el-select v-model="algorithm" style="width: 140px">
          <el-option v-for="item in algorithms" :key="item" :value="item" :label="item" />
        </el-select>
        <el-button type="primary" :loading="busy" data-testid="hash-run" @click="calculate">计算</el-button>
        <el-button :disabled="!result" @click="copyText(result)">复制结果</el-button>
        <span class="status">{{ message }}</span>
      </div>

      <div v-if="result" class="result" data-testid="hash-result">
        <code>{{ result }}</code>
      </div>
    </el-card>
  </ToolPage>
</template>

<style scoped>
.tool-card {
  border-radius: var(--radius);
}

.mode {
  margin-bottom: 14px;
}

.file-row {
  display: flex;
  gap: 8px;
}

.code-area :deep(textarea) {
  font-family: var(--font-mono);
  font-size: 12px;
}

.actions {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
  margin-top: 14px;
}

.status {
  color: var(--text-muted);
  font-size: 12px;
}

.result {
  margin-top: 14px;
  padding: 12px 14px;
  border: 1px solid var(--border);
  border-radius: var(--radius-sm);
  background: var(--surface-alt);
  overflow-wrap: anywhere;
}

.result code {
  color: var(--accent);
  font-size: 13px;
}
</style>
