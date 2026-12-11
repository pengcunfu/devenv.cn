<script setup lang="ts">
import { ref } from 'vue'
import { ElMessage } from 'element-plus'
import ToolPage from '@/components/tools/ToolPage.vue'
import { rpc } from '@/bridge/rpc'
import type { RegexMatch } from '@/bridge/contracts'

const pattern = ref('(?<order>[A-Z]-\\d{4}-\\d{3})|([\\w.+-]+@[\\w-]+\\.[\\w.]+)')
const input = ref(
  '订单号：A-2026-001，邮箱：alice@example.com\n订单号：B-2026-002，邮箱：bob@test.org\n没有匹配的一行',
)
const ignoreCase = ref(false)
const multiline = ref(true)
const singleline = ref(false)
const matches = ref<RegexMatch[]>([])
const summary = ref('输入表达式与文本后点击「匹配」')
const error = ref('')
const busy = ref(false)

async function test() {
  busy.value = true
  try {
    const result = await rpc.invoke('regex.test', {
      pattern: pattern.value,
      input: input.value,
      ignoreCase: ignoreCase.value,
      multiline: multiline.value,
      singleline: singleline.value,
    })
    matches.value = result.matches
    error.value = result.error
    summary.value = result.ok
      ? `匹配 ${result.matches.length} 处 · ${result.elapsedMs} ms${result.truncated ? '（已截断到 2000 条）' : ''}`
      : '表达式有误，请检查下方提示'
  } catch (exception) {
    ElMessage.error(exception instanceof Error ? exception.message : String(exception))
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <ToolPage
    title="正则测试器"
    description="使用 .NET 正则引擎匹配文本，列出每处命中的位置、长度与捕获组。匹配超过 2 秒会自动中止。"
    test-id="tool-regex"
  >
    <el-card shadow="never" class="tool-card">
      <el-input v-model="pattern" placeholder="正则表达式" class="pattern" spellcheck="false" />
      <div class="options">
        <el-checkbox v-model="ignoreCase">忽略大小写</el-checkbox>
        <el-checkbox v-model="multiline">多行（^ / $ 匹配每行）</el-checkbox>
        <el-checkbox v-model="singleline">单行（. 匹配换行）</el-checkbox>
      </div>
      <el-input
        v-model="input"
        type="textarea"
        :autosize="{ minRows: 8, maxRows: 18 }"
        class="code-area"
        placeholder="测试文本"
        spellcheck="false"
      />
      <div class="actions">
        <el-button type="primary" :loading="busy" data-testid="regex-run" @click="test">匹配</el-button>
        <el-button @click="matches = []; summary = '输入表达式与文本后点击「匹配」'; error = ''">清空结果</el-button>
        <span class="status" :class="{ error }">{{ summary }}</span>
      </div>
      <el-alert v-if="error" type="error" :title="error" show-icon :closable="false" class="error-alert" />
    </el-card>

    <el-card shadow="never" class="tool-card">
      <template #header><span>匹配结果（{{ matches.length }}）</span></template>
      <el-table :data="matches" height="320" size="small">
        <el-table-column prop="index" label="位置" width="90" />
        <el-table-column prop="length" label="长度" width="90" />
        <el-table-column prop="value" label="命中文本" min-width="220" show-overflow-tooltip />
        <el-table-column label="捕获组" min-width="240" show-overflow-tooltip>
          <template #default="{ row }">{{ row.groups.join('  ') }}</template>
        </el-table-column>
      </el-table>
    </el-card>
  </ToolPage>
</template>

<style scoped>
.tool-card {
  border-radius: var(--radius);
}

.pattern :deep(input) {
  font-family: var(--font-mono);
}

.options {
  display: flex;
  flex-wrap: wrap;
  gap: 14px;
  margin: 10px 0;
}

.code-area :deep(textarea) {
  font-family: var(--font-mono);
  font-size: 12px;
  line-height: 1.6;
}

.actions {
  display: flex;
  align-items: center;
  gap: 8px;
  margin-top: 12px;
}

.status {
  margin-left: 8px;
  color: var(--text-muted);
  font-size: 12px;
}

.status.error {
  color: var(--danger);
}

.error-alert {
  margin-top: 10px;
}
</style>
