<script setup lang="ts">
import { ref } from 'vue'
import { ElMessage } from 'element-plus'
import ToolPage from '@/components/tools/ToolPage.vue'
import { rpc } from '@/bridge/rpc'
import type { ImageConvertResult } from '@/bridge/contracts'

const files = ref<string[]>([])
const format = ref('png')
const quality = ref(95)
const outputDirectory = ref('')
const results = ref<ImageConvertResult[]>([])
const message = ref('')
const busy = ref(false)
const formats = ['png', 'jpg', 'webp', 'bmp', 'gif', 'tiff', 'ico']

async function pickFiles() {
  try {
    const result = await rpc.invoke('dialog.pickFiles', {
      filter: '图片|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tiff;*.tif;*.webp;*.ico|所有文件|*.*',
    })
    if (result.paths.length > 0)
      files.value = result.paths
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function pickOutputDirectory() {
  try {
    const result = await rpc.invoke('dialog.pickFolder')
    if (result.path) outputDirectory.value = result.path
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function convert() {
  if (files.value.length === 0) {
    message.value = '请先选择图片'
    return
  }
  busy.value = true
  try {
    const result = await rpc.invoke('image.convert', {
      files: files.value,
      format: format.value,
      outputDirectory: outputDirectory.value || undefined,
      quality: quality.value,
    })
    results.value = result.results
    message.value = `完成：${result.successCount}/${result.totalCount}`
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
    title="图像格式转换器"
    description="批量把图片转换为 png / jpg / webp / bmp / gif / tiff / ico，可指定输出目录与质量。"
    test-id="tool-image"
  >
    <el-card shadow="never" class="tool-card">
      <div class="file-row">
        <el-input :model-value="files.length === 0 ? '' : `${files.length} 个文件`" readonly placeholder="选择要转换的图片" />
        <el-button @click="pickFiles">选择图片</el-button>
        <el-button @click="files = []; results = []; message = ''">清空</el-button>
      </div>

      <div class="options">
        <span class="field-hint">目标格式</span>
        <el-select v-model="format" style="width: 130px">
          <el-option v-for="item in formats" :key="item" :value="item" :label="item.toUpperCase()" />
        </el-select>
        <span class="field-hint">质量</span>
        <el-slider v-model="quality" :min="1" :max="100" style="width: 220px" />
        <span class="field-hint">{{ quality }}</span>
      </div>

      <div class="file-row">
        <el-input v-model="outputDirectory" placeholder="输出目录（留空则与源文件同目录）" />
        <el-button @click="pickOutputDirectory">选择目录</el-button>
      </div>

      <div class="actions">
        <el-button type="primary" :loading="busy" data-testid="image-convert" @click="convert">开始转换</el-button>
        <span class="status">{{ message }}</span>
      </div>
    </el-card>

    <el-card shadow="never" class="tool-card">
      <template #header><span>结果（{{ results.length }}）</span></template>
      <el-table :data="results" size="small" height="360">
        <el-table-column prop="input" label="输入" min-width="240" show-overflow-tooltip />
        <el-table-column prop="output" label="输出" min-width="240" show-overflow-tooltip />
        <el-table-column label="状态" width="100">
          <template #default="{ row }">
            <el-tag size="small" effect="plain" :type="row.success ? 'success' : 'danger'">
              {{ row.success ? '成功' : '失败' }}
            </el-tag>
          </template>
        </el-table-column>
        <el-table-column prop="error" label="错误" min-width="160" show-overflow-tooltip />
      </el-table>
    </el-card>
  </ToolPage>
</template>

<style scoped>
.tool-card {
  border-radius: var(--radius);
}

.file-row {
  display: flex;
  gap: 8px;
  margin-bottom: 12px;
}

.options {
  display: flex;
  align-items: center;
  gap: 10px;
  margin-bottom: 12px;
}

.field-hint {
  color: var(--text-muted);
  font-size: 12px;
}

.actions {
  display: flex;
  align-items: center;
  gap: 10px;
  margin-top: 12px;
}

.status {
  color: var(--text-muted);
  font-size: 12px;
}
</style>
