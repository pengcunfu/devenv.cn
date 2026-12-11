<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref } from 'vue'
import { ElMessage } from 'element-plus'
import { rpc } from '@/bridge/rpc'

const props = defineProps<{
  modelValue: string
  label?: string
}>()

const emit = defineEmits<{
  (event: 'update:modelValue', value: string): void
}>()

const recording = ref(false)
const unsubscribers: Array<() => void> = []

async function start() {
  try {
    const result = await rpc.invoke('hotkeys.beginCapture')
    if (!result.ok) {
      ElMessage.warning(result.message)
      return
    }
    recording.value = true
    ElMessage.info(result.message || '请按下组合键，Esc 取消')
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function cancel() {
  recording.value = false
  try {
    await rpc.invoke('hotkeys.cancelCapture')
  } catch {
    // 取消失败时状态已经复位
  }
}

onMounted(() => {
  unsubscribers.push(
    rpc.on('hotkeys.captured', (payload) => {
      // 只有正在录制的输入框处理结果；其他输入框保持原值。
      if (!recording.value) return
      recording.value = false
      emit('update:modelValue', payload.hotkey)
      ElMessage.success(`已录制 ${payload.hotkey}`)
    }),
    rpc.on('hotkeys.cancelled', () => {
      if (!recording.value) return
      recording.value = false
    }),
    rpc.on('hotkeys.captureError', (payload) => {
      if (!recording.value) return
      recording.value = false
      ElMessage.warning(payload.message || '快捷键无效')
    }),
  )
})

onBeforeUnmount(() => {
  for (const unsubscribe of unsubscribers)
    unsubscribe()
  if (recording.value)
    void rpc.invoke('hotkeys.cancelCapture').catch(() => {})
})
</script>

<template>
  <div class="hotkey-input" :data-recording="recording">
    <span v-if="label" class="hotkey-label">{{ label }}</span>
    <el-input
      :model-value="recording ? '请按下组合键…' : (props.modelValue || '未设置')"
      readonly
      class="hotkey-box"
    >
      <template #append>
        <el-button data-testid="hotkey-record" @click="recording ? cancel() : start()">
          {{ recording ? '取消' : '录制' }}
        </el-button>
      </template>
    </el-input>
  </div>
</template>

<style scoped>
.hotkey-input {
  display: flex;
  flex-direction: column;
  gap: 6px;
  max-width: 320px;
}

.hotkey-label {
  color: var(--text-secondary);
  font-size: 12px;
}

.hotkey-box :deep(.el-input__inner) {
  font-family: var(--font-mono);
}

.hotkey-input[data-recording='true'] .hotkey-box :deep(.el-input__wrapper) {
  box-shadow: 0 0 0 1px var(--accent) inset;
}
</style>
