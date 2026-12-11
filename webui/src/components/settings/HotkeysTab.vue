<script setup lang="ts">
import { computed } from 'vue'
import HotkeyInput from './HotkeyInput.vue'
import { useSettingsStore } from '@/stores/settings'
import { useSigXorSettingsStore } from '@/stores/sigxorSettings'

const settings = useSettingsStore()
const sigxor = useSigXorSettingsStore()

const config = computed(() => settings.config)
const sx = computed(() => sigxor.settings)

const voiceOptions = [
  { value: 'right-alt', label: '右 Alt（默认）' },
  { value: 'left-alt', label: '左 Alt' },
  { value: 'right-ctrl', label: '右 Ctrl' },
  { value: 'left-ctrl', label: '左 Ctrl' },
  { value: 'caps-lock', label: 'Caps Lock' },
]

const captureOptions = [
  { value: 'alt', label: 'Alt + `' },
  { value: 'ctrl', label: 'Ctrl + `' },
  { value: 'ctrl+shift', label: 'Ctrl + Shift + `' },
  { value: 'win', label: 'Win + `' },
]

const previewKeys = [
  'Space', 'Enter', 'Tab', 'Esc', '`', 'F1', 'F2', 'F3', 'F4', 'F5', 'F6',
  'F7', 'F8', 'F9', 'F10', 'F11', 'F12', 'Insert', 'Delete', 'Home', 'End',
  'PageUp', 'PageDown', 'Left', 'Up', 'Right', 'Down',
]

function previewLabel(key: string) {
  switch (key) {
    case 'Space': return '空格'
    case 'Enter': return '回车'
    case '`': return '反引号'
    default: return key
  }
}

const captureHint = computed(() => {
  if (!sx.value) return ''
  const voice = voiceOptions.find((item) => item.value === sx.value!.voice.shortcut)?.label ?? '右 Alt'
  if (sx.value.capture.allowBareBacktick) return '当前截屏快捷键：`（无修饰）'
  const modifier = captureOptions.find((item) => item.value === sx.value!.capture.modifier)?.label ?? 'Alt + `'
  if (modifier.startsWith('Alt')) return `当前截屏快捷键：${voice.includes('左') ? '右 Alt' : '左 Alt'} + \``
  return `当前截屏快捷键：${modifier}（语音占用同侧修饰键时会自动换另一侧）`
})
</script>

<template>
  <div class="settings-tab" data-testid="settings-hotkeys-tab">
    <el-card v-if="config" shadow="never" class="settings-card">
      <template #header><span>全局热键</span></template>
      <el-alert
        type="info"
        :closable="false"
        show-icon
        title="点击「录制」后直接按下组合键，Esc 取消；快捷键至少包含 Ctrl、Alt、Win 之一。"
      />
      <div class="hotkey-list">
        <HotkeyInput v-model="config.showWindowHotkey" label="显示主窗口" />
        <HotkeyInput v-model="config.clipboardHotkey" label="熔岩剪贴板" />
        <HotkeyInput v-model="config.translatorHotkey" label="熔岩翻译" />
      </div>
    </el-card>

    <el-card v-if="sx" shadow="never" class="settings-card">
      <template #header><span>语音输入与区域截屏</span></template>
      <el-form label-width="170px" label-position="left">
        <el-form-item label="语音输入键">
          <el-select v-model="sx.voice.shortcut" style="width: 260px">
            <el-option
              v-for="option in voiceOptions"
              :key="option.value"
              :value="option.value"
              :label="option.label"
            />
          </el-select>
        </el-form-item>

        <el-form-item label="启用区域截屏">
          <el-switch v-model="sx.capture.enabled" />
        </el-form-item>

        <el-form-item label="区域截屏修饰键">
          <el-select v-model="sx.capture.modifier" style="width: 260px" :disabled="!sx.capture.enabled">
            <el-option
              v-for="option in captureOptions"
              :key="option.value"
              :value="option.value"
              :label="option.label"
            />
          </el-select>
        </el-form-item>

        <el-form-item label="无修饰反引号">
          <div class="field-row">
            <el-switch v-model="sx.capture.allowBareBacktick" :disabled="!sx.capture.enabled" />
            <span class="field-hint">兼容笔记本 Fn + `，与视频预览键冲突时请关闭</span>
          </div>
        </el-form-item>

        <el-form-item label="当前组合">
          <span class="field-hint">{{ captureHint }}</span>
        </el-form-item>
      </el-form>
    </el-card>

    <el-card v-if="sx" shadow="never" class="settings-card">
      <template #header><span>文件快速预览</span></template>
      <el-alert
        type="info"
        :closable="false"
        show-icon
        title="仅在资源管理器前台且焦点不在输入框时生效；打开与关闭都只支持单键。"
      />
      <el-form label-width="170px" label-position="left" class="preview-form">
        <el-form-item label="打开预览">
          <el-select v-model="sx.preview.openShortcut" style="width: 200px">
            <el-option
              v-for="key in previewKeys"
              :key="key"
              :value="key"
              :label="previewLabel(key)"
            />
          </el-select>
        </el-form-item>
        <el-form-item label="关闭预览">
          <el-select v-model="sx.preview.closeShortcut" style="width: 200px">
            <el-option
              v-for="key in previewKeys"
              :key="key"
              :value="key"
              :label="previewLabel(key)"
            />
          </el-select>
        </el-form-item>
      </el-form>
    </el-card>
  </div>
</template>

<style scoped>
.settings-tab {
  display: flex;
  flex-direction: column;
  gap: 14px;
}

.settings-card {
  border-radius: var(--radius);
}

.hotkey-list {
  display: flex;
  flex-wrap: wrap;
  gap: 16px;
  margin-top: 16px;
}

.field-row {
  display: flex;
  align-items: center;
  gap: 12px;
}

.field-hint {
  color: var(--text-muted);
  font-size: 12px;
}

.preview-form {
  margin-top: 12px;
}
</style>
