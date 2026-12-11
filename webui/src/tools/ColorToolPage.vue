<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { ElMessage } from 'element-plus'
import ToolPage from '@/components/tools/ToolPage.vue'
import { rpc } from '@/bridge/rpc'
import type { ColorResult } from '@/bridge/contracts'
import { copyText } from '@/utils/tools'

const hexInput = ref('#3B82F6')
const red = ref(59)
const green = ref(130)
const blue = ref(246)
const alpha = ref(255)
const result = ref<ColorResult | null>(null)
const busy = ref(false)

async function applyHex(hex = hexInput.value) {
  busy.value = true
  try {
    const response = await rpc.invoke('color.convert', { hex })
    applyResult(response)
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  } finally {
    busy.value = false
  }
}

async function applyRgba() {
  busy.value = true
  try {
    const response = await rpc.invoke('color.convert', {
      r: red.value,
      g: green.value,
      b: blue.value,
      a: alpha.value,
    })
    applyResult(response)
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  } finally {
    busy.value = false
  }
}

function applyResult(response: ColorResult) {
  result.value = response
  if (!response.ok) {
    ElMessage.warning(response.error)
    return
  }

  hexInput.value = response.hex
  const match = /^#([0-9a-f]{2})?([0-9a-f]{2})([0-9a-f]{2})([0-9a-f]{2})$/i.exec(response.hex)
  if (match) {
    if (match[1]) alpha.value = parseInt(match[1], 16)
    else alpha.value = 255
    red.value = parseInt(match[2], 16)
    green.value = parseInt(match[3], 16)
    blue.value = parseInt(match[4], 16)
  }
}

onMounted(() => applyHex())
</script>

<template>
  <ToolPage
    title="颜色工具"
    description="HEX / RGB / HSL 互转、RGBA 滑杆调色与同色系色板。"
    test-id="tool-color"
  >
    <div class="color-grid">
      <el-card shadow="never" class="tool-card">
        <template #header><span>输入</span></template>
        <div class="hex-row">
          <el-input v-model="hexInput" placeholder="#RRGGBB 或 #AARRGGBB" @keyup.enter="applyHex()" />
          <el-button type="primary" :loading="busy" data-testid="color-apply" @click="applyHex()">应用</el-button>
        </div>

        <div class="sliders">
          <label>R <el-slider v-model="red" :min="0" :max="255" @change="applyRgba" /></label>
          <label>G <el-slider v-model="green" :min="0" :max="255" @change="applyRgba" /></label>
          <label>B <el-slider v-model="blue" :min="0" :max="255" @change="applyRgba" /></label>
          <label>A <el-slider v-model="alpha" :min="0" :max="255" @change="applyRgba" /></label>
        </div>

        <div class="preview" :style="{ background: result?.hex ?? '#3B82F6' }" />
        <el-button @click="applyHex('#3B82F6')">重置为默认蓝</el-button>
      </el-card>

      <el-card shadow="never" class="tool-card">
        <template #header><span>结果</span></template>
        <div class="value-row">
          <span class="value-label">HEX</span>
          <code>{{ result?.hex ?? '—' }}</code>
          <el-button size="small" text @click="copyText(result?.hex ?? '')">复制</el-button>
        </div>
        <div class="value-row">
          <span class="value-label">RGB</span>
          <code>{{ result?.rgb ?? '—' }}</code>
          <el-button size="small" text @click="copyText(result?.rgb ?? '')">复制</el-button>
        </div>
        <div class="value-row">
          <span class="value-label">HSL</span>
          <code>{{ result?.hsl ?? '—' }}</code>
          <el-button size="small" text @click="copyText(result?.hsl ?? '')">复制</el-button>
        </div>

        <el-divider />
        <div class="field-label">同色系色板</div>
        <div class="palette">
          <button
            v-for="swatch in result?.palette ?? []"
            :key="swatch"
            type="button"
            class="swatch"
            :style="{ background: swatch }"
            :title="swatch"
            @click="applyHex(swatch)"
          />
        </div>
      </el-card>
    </div>
  </ToolPage>
</template>

<style scoped>
.color-grid {
  display: grid;
  grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
  gap: 14px;
}

.tool-card {
  border-radius: var(--radius);
}

.hex-row {
  display: flex;
  gap: 8px;
  margin-bottom: 12px;
}

.sliders {
  display: flex;
  flex-direction: column;
  gap: 6px;
}

.sliders label {
  display: grid;
  grid-template-columns: 20px minmax(0, 1fr);
  align-items: center;
  gap: 12px;
  color: var(--text-secondary);
  font-size: 12px;
}

.preview {
  height: 72px;
  margin: 14px 0;
  border: 1px solid var(--border);
  border-radius: var(--radius);
}

.value-row {
  display: flex;
  align-items: center;
  gap: 10px;
  padding: 6px 0;
  border-bottom: 1px dashed var(--border);
}

.value-label {
  width: 42px;
  color: var(--text-muted);
  font-size: 12px;
}

.value-row code {
  flex: 1;
  color: var(--accent);
  font-family: var(--font-mono);
  font-size: 13px;
}

.field-label {
  margin-bottom: 8px;
  color: var(--text-secondary);
  font-size: 12px;
}

.palette {
  display: grid;
  grid-template-columns: repeat(9, minmax(0, 1fr));
  gap: 6px;
}

.swatch {
  aspect-ratio: 1;
  border: 1px solid var(--border);
  border-radius: 6px;
  cursor: pointer;
}

@media (max-width: 900px) {
  .color-grid {
    grid-template-columns: 1fr;
  }
}
</style>
