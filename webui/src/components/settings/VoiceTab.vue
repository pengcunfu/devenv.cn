<script setup lang="ts">
import { computed } from 'vue'
import { useSigXorSettingsStore } from '@/stores/sigxorSettings'

const sigxor = useSigXorSettingsStore()
const settings = computed(() => sigxor.settings)

const languages = [
  { value: 'auto', label: '自动' },
  { value: 'zh-CN', label: '中文' },
  { value: 'en-US', label: 'English' },
  { value: 'yue', label: '粤语' },
  { value: 'ja', label: '日语' },
  { value: 'ko', label: '韩语' },
]
</script>

<template>
  <div class="settings-tab" data-testid="settings-voice-tab">
    <el-card v-if="settings" shadow="never" class="settings-card">
      <template #header><span>语音输入</span></template>
      <el-alert
        type="info"
        :closable="false"
        show-icon
        title="语音与截屏的快捷键在「快捷键」页修改；这里只调整引擎、语言与行为。"
      />
      <el-form label-width="190px" label-position="left" class="voice-form">
        <el-form-item label="识别引擎">
          <el-select v-model="settings.voice.engine" style="width: 280px">
            <el-option value="sensevoice" label="SenseVoice（推荐）" />
          </el-select>
        </el-form-item>

        <el-form-item label="识别语言">
          <el-select v-model="settings.voice.language" style="width: 280px">
            <el-option
              v-for="item in languages"
              :key="item.value"
              :value="item.value"
              :label="item.label"
            />
          </el-select>
        </el-form-item>

        <el-form-item label="行为">
          <div class="checks">
            <el-checkbox v-model="settings.voice.useClipboard">使用剪贴板粘贴识别结果</el-checkbox>
            <el-checkbox v-model="settings.voice.autoStartService">启动后自动启动语音服务（模型已安装时）</el-checkbox>
            <el-checkbox v-model="settings.ui.showNotifications">显示操作通知</el-checkbox>
            <el-checkbox v-model="settings.voice.debugMode">调试模式（输出诊断日志）</el-checkbox>
            <el-checkbox v-model="settings.voice.saveAudioFiles">保存录音 WAV 到 Documents\FNSoftware\SigXor\Audio</el-checkbox>
          </div>
        </el-form-item>

        <el-form-item label="长按阈值（秒）">
          <el-input-number v-model="settings.voice.holdThresholdSeconds" :min="0.1" :max="5" :step="0.1" />
          <span class="field-hint">按住语音键超过该时长后松手结束录音</span>
        </el-form-item>

        <el-form-item label="输入延迟（秒）">
          <el-input-number v-model="settings.voice.typingDelay" :min="0" :max="2" :step="0.05" />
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

.voice-form {
  margin-top: 12px;
}

.checks {
  display: flex;
  flex-direction: column;
  gap: 6px;
}

.field-hint {
  margin-left: 12px;
  color: var(--text-muted);
  font-size: 12px;
}
</style>
