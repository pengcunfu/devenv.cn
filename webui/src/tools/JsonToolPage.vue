<script setup lang="ts">
import { ref } from 'vue'
import { ElMessage } from 'element-plus'
import ToolPage from '@/components/tools/ToolPage.vue'
import { rpc } from '@/bridge/rpc'
import { copyText } from '@/utils/tools'

const text = ref('{\n  "hello": "world"\n}')
const message = ref('')
const busy = ref(false)

async function run(minify: boolean) {
  busy.value = true
  try {
    const result = await rpc.invoke('json.format', { text: text.value, minify })
    if (result.ok) {
      text.value = result.text
      message.value = minify ? '已压缩' : '已格式化'
    } else {
      message.value = result.error
      ElMessage.warning(result.error)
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
    title="JSON 格式化器"
    description="格式化、压缩并校验 JSON。格式化使用两空格缩进，压缩输出单行。"
    test-id="tool-json"
  >
    <el-card shadow="never" class="tool-card">
      <div class="actions">
        <el-button type="primary" :loading="busy" data-testid="json-format" @click="run(false)">格式化</el-button>
        <el-button :loading="busy" @click="run(true)">压缩</el-button>
        <el-button @click="copyText(text)">复制</el-button>
        <el-button @click="text = ''; message = ''">清空</el-button>
        <span v-if="message" class="status">{{ message }}</span>
      </div>
      <el-input
        v-model="text"
        type="textarea"
        :autosize="{ minRows: 18, maxRows: 32 }"
        class="code-area"
        data-testid="json-input"
        spellcheck="false"
      />
    </el-card>
  </ToolPage>
</template>

<style scoped>
.tool-card {
  border-radius: var(--radius);
}

.actions {
  display: flex;
  align-items: center;
  gap: 8px;
  margin-bottom: 12px;
}

.status {
  margin-left: 8px;
  color: var(--text-muted);
  font-size: 12px;
}

.code-area :deep(textarea) {
  font-family: var(--font-mono);
  font-size: 13px;
  line-height: 1.6;
}
</style>
