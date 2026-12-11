<script setup lang="ts">
import { computed, onBeforeUnmount, ref, shallowRef, watch, type Component } from 'vue'
import VueOfficeDocx from '@vue-office/docx'
import VueOfficeExcel from '@vue-office/excel'
import VueOfficePptx from '@vue-office/pptx'
import '@vue-office/docx/lib/index.css'
import '@vue-office/excel/lib/index.css'

const props = defineProps<{
  url: string
  type: 'docx' | 'excel' | 'pptx'
  name: string
}>()

const buffer = shallowRef<ArrayBuffer | null>(null)
const loading = ref(true)
const error = ref('')
const rendered = ref(false)
let renderTimer: ReturnType<typeof setTimeout> | undefined

const officeComponent = computed<Component>(() => {
  if (props.type === 'docx') return VueOfficeDocx as unknown as Component
  if (props.type === 'pptx') return VueOfficePptx as unknown as Component
  return VueOfficeExcel as unknown as Component
})

async function load() {
  if (renderTimer)
    clearTimeout(renderTimer)
  buffer.value = null
  loading.value = true
  rendered.value = false
  error.value = ''
  try {
    const response = await fetch(props.url, { cache: 'no-store' })
    if (!response.ok)
      throw new Error(`读取文档失败（HTTP ${response.status}）`)
    buffer.value = await response.arrayBuffer()
    // 个别渲染库不保证触发 rendered；超时后收起遮罩，避免挡住已经渲染出的内容。
    renderTimer = setTimeout(() => {
      rendered.value = true
    }, 4000)
  } catch (exception) {
    error.value = exception instanceof Error ? exception.message : String(exception)
  } finally {
    loading.value = false
  }
}

function onRendered() {
  if (renderTimer)
    clearTimeout(renderTimer)
  rendered.value = true
}

function onError(event: unknown) {
  if (renderTimer)
    clearTimeout(renderTimer)
  rendered.value = true
  const message = event instanceof Error
    ? event.message
    : typeof event === 'string'
      ? event
      : '文档渲染失败'
  error.value = message
}

watch(() => props.url, () => void load(), { immediate: true })

onBeforeUnmount(() => {
  if (renderTimer)
    clearTimeout(renderTimer)
})
</script>

<template>
  <div class="office-preview" data-testid="office-preview">
    <el-alert
      v-if="error"
      type="error"
      :title="error"
      :description="name"
      show-icon
      :closable="false"
    />
    <div v-else class="office-stage">
      <component
        :is="officeComponent"
        v-if="buffer"
        :src="buffer"
        class="office-document"
        @rendered="onRendered"
        @error="onError"
      />
      <div v-if="loading || !rendered" class="office-loading">
        <span class="office-spinner" />
        <span>{{ loading ? '正在读取文档…' : '正在渲染文档…' }}</span>
      </div>
    </div>
  </div>
</template>

<style scoped>
.office-preview {
  height: calc(100vh - 150px);
  min-height: 320px;
  overflow: hidden;
  border: 1px solid var(--border);
  border-radius: var(--radius-sm);
  background: var(--surface);
}

.office-stage {
  position: relative;
  height: 100%;
  overflow: auto;
  background: #f3f4f6;
}

.office-document {
  min-height: 100%;
  background: #fff;
}

.office-loading {
  position: absolute;
  inset: 0;
  display: flex;
  align-items: center;
  justify-content: center;
  gap: 8px;
  color: var(--text-muted);
  font-size: 13px;
  background: var(--surface);
}

.office-spinner {
  width: 18px;
  height: 18px;
  border: 2px solid var(--border);
  border-top-color: var(--accent, #2563eb);
  border-radius: 50%;
  animation: office-spin 0.8s linear infinite;
}

@keyframes office-spin {
  to { transform: rotate(360deg); }
}
</style>
