<script setup lang="ts">
import { ref } from 'vue'
import { ElMessage } from 'element-plus'
import ToolPage from '@/components/tools/ToolPage.vue'
import { rpc } from '@/bridge/rpc'
import type { DiffLine } from '@/bridge/contracts'

const left = ref('燧岚开发盒子 1.2.0\n支持表格视图\n支持卡片视图\n主题跟随系统')
const right = ref('燧岚开发盒子 1.3.0\n支持表格视图\n支持列表视图\n主题跟随系统\n新增文本对比工具')
const ignoreCase = ref(false)
const ignoreWhitespace = ref(false)
const lines = ref<DiffLine[]>([])
const summary = ref('把两段文本分别粘贴到左右两侧，然后点击「开始对比」')
const error = ref('')
const busy = ref(false)

async function compare() {
  busy.value = true
  try {
    const result = await rpc.invoke('textdiff.compare', {
      left: left.value,
      right: right.value,
      ignoreCase: ignoreCase.value,
      ignoreWhitespace: ignoreWhitespace.value,
    })
    lines.value = result.lines
    error.value = result.error
    summary.value = result.ok
      ? `共 ${result.lines.length} 行 · 新增 ${result.addedCount} 行 · 删除 ${result.removedCount} 行`
      : '对比失败'
  } catch (exception) {
    ElMessage.error(exception instanceof Error ? exception.message : String(exception))
  } finally {
    busy.value = false
  }
}

function swap() {
  ;[left.value, right.value] = [right.value, left.value]
  void compare()
}
</script>

<template>
  <ToolPage
    title="文本对比"
    description="逐行比较两段文本，标出新增与删除行；单侧最多 3000 行。"
    test-id="tool-text-diff"
  >
    <el-card shadow="never" class="tool-card">
      <div class="options">
        <el-checkbox v-model="ignoreCase">忽略大小写</el-checkbox>
        <el-checkbox v-model="ignoreWhitespace">忽略空白差异</el-checkbox>
        <el-button type="primary" :loading="busy" data-testid="diff-run" @click="compare">开始对比</el-button>
        <el-button @click="swap">交换左右</el-button>
        <el-button @click="left = ''; right = ''; lines = []; summary = '把两段文本分别粘贴到左右两侧，然后点击「开始对比」'">清空</el-button>
        <span class="status" :class="{ error }">{{ summary }}</span>
      </div>

      <div class="diff-inputs">
        <div>
          <div class="field-label">左侧文本</div>
          <el-input v-model="left" type="textarea" :autosize="{ minRows: 10, maxRows: 18 }" class="code-area" spellcheck="false" />
        </div>
        <div>
          <div class="field-label">右侧文本</div>
          <el-input v-model="right" type="textarea" :autosize="{ minRows: 10, maxRows: 18 }" class="code-area" spellcheck="false" />
        </div>
      </div>
    </el-card>

    <el-card shadow="never" class="tool-card">
      <template #header><span>差异结果（{{ lines.length }} 行）</span></template>
      <div class="diff-list">
        <div
          v-for="(line, index) in lines"
          :key="index"
          class="diff-line"
          :class="line.kind.toLowerCase()"
        >
          <span class="line-no">{{ line.oldLine || '' }}</span>
          <span class="line-no">{{ line.newLine || '' }}</span>
          <span class="sign">{{ line.kind === 'Added' ? '+' : line.kind === 'Removed' ? '-' : ' ' }}</span>
          <span class="line-text">{{ line.text || ' ' }}</span>
        </div>
        <div v-if="lines.length === 0" class="empty">暂无差异结果</div>
      </div>
    </el-card>
  </ToolPage>
</template>

<style scoped>
.tool-card {
  border-radius: var(--radius);
}

.options {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 12px;
  margin-bottom: 12px;
}

.diff-inputs {
  display: grid;
  grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
  gap: 12px;
}

.field-label {
  margin-bottom: 6px;
  color: var(--text-secondary);
  font-size: 12px;
}

.code-area :deep(textarea) {
  font-family: var(--font-mono);
  font-size: 12px;
  line-height: 1.6;
}

.status {
  margin-left: auto;
  color: var(--text-muted);
  font-size: 12px;
}

.status.error {
  color: var(--danger);
}

.diff-list {
  max-height: 460px;
  overflow: auto;
  border: 1px solid var(--border);
  border-radius: var(--radius-sm);
  background: var(--surface-alt);
  font-family: var(--font-mono);
  font-size: 12px;
  line-height: 1.7;
}

.diff-line {
  display: grid;
  grid-template-columns: 48px 48px 20px minmax(0, 1fr);
  gap: 4px;
  padding: 1px 8px;
  white-space: pre-wrap;
  word-break: break-all;
}

.diff-line.added {
  background: rgba(5, 150, 105, 0.14);
}

.diff-line.removed {
  background: rgba(220, 38, 38, 0.14);
}

.line-no {
  color: var(--text-muted);
  text-align: right;
}

.sign {
  color: var(--text-secondary);
  text-align: center;
}

.line-text {
  color: var(--text);
}

.empty {
  padding: 24px;
  color: var(--text-muted);
  text-align: center;
}

@media (max-width: 900px) {
  .diff-inputs {
    grid-template-columns: 1fr;
  }
}
</style>
