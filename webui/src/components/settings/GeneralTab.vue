<script setup lang="ts">
import { computed } from 'vue'
import { useSettingsStore } from '@/stores/settings'
import { useSigXorSettingsStore } from '@/stores/sigxorSettings'

const settings = useSettingsStore()
const sigxor = useSigXorSettingsStore()

const config = computed(() => settings.config)
const preview = computed(() => sigxor.settings)

async function onDarkChange(value: string | number | boolean) {
  await settings.setDarkMode(Boolean(value))
}
</script>

<template>
  <div class="settings-tab" data-testid="settings-general-tab">
    <el-alert
      v-if="settings.error"
      type="error"
      :title="settings.error"
      show-icon
      :closable="false"
    />

    <el-card v-if="config" shadow="never" class="settings-card">
      <template #header><span>常规</span></template>
      <el-form label-width="170px" label-position="left">
        <el-form-item label="深色模式">
          <div class="field-row">
            <el-switch
              :model-value="config.darkMode"
              data-testid="theme-toggle"
              @change="onDarkChange"
            />
            <span class="field-hint">立即切换 WebView 主题，保存后写入 data.json</span>
          </div>
        </el-form-item>

        <el-form-item label="显示托盘图标">
          <el-switch v-model="config.trayIcon" />
        </el-form-item>

        <el-form-item label="开机自启">
          <div class="field-row">
            <el-switch v-model="config.selfStarting" />
            <span class="field-hint">写入 HKCU Run，唯一自启开关</span>
          </div>
        </el-form-item>

        <el-form-item label="环境根目录">
          <el-input v-model="config.baseEnvPath" placeholder="留空使用默认目录" />
        </el-form-item>

        <el-form-item label="界面语言">
          <el-input v-model="config.language" />
        </el-form-item>
      </el-form>
    </el-card>

    <el-card v-if="preview" shadow="never" class="settings-card">
      <template #header><span>文件预览</span></template>
      <el-form label-width="170px" label-position="left">
        <el-form-item label="修改前自动备份">
          <el-switch v-model="preview.backupEnabled" />
        </el-form-item>
        <el-form-item label="启动时检查更新">
          <el-switch v-model="preview.checkUpdatesOnStartup" />
        </el-form-item>
        <el-form-item label="等宽字体">
          <el-input v-model="preview.textFontFamily" placeholder="Consolas" />
        </el-form-item>
        <el-form-item label="文本字号">
          <el-input-number v-model="preview.textFontSize" :min="8" :max="72" :step="1" />
        </el-form-item>
        <el-form-item label="十六进制字号">
          <el-input-number v-model="preview.hexFontSize" :min="8" :max="32" :step="1" />
        </el-form-item>
        <el-form-item label="每行字节数">
          <el-input-number v-model="preview.bytesPerRow" :min="8" :max="32" :step="8" />
        </el-form-item>
      </el-form>
    </el-card>

    <el-alert
      v-if="sigxor.error"
      type="warning"
      :title="sigxor.error"
      show-icon
      :closable="false"
    />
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

.card-header {
  font-weight: 600;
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
</style>
