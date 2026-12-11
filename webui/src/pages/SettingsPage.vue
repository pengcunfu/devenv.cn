<script setup lang="ts">
import { onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ElMessage } from 'element-plus'
import GeneralTab from '@/components/settings/GeneralTab.vue'
import HotkeysTab from '@/components/settings/HotkeysTab.vue'
import VoiceTab from '@/components/settings/VoiceTab.vue'
import ServiceTab from '@/components/settings/ServiceTab.vue'
import { rpc } from '@/bridge/rpc'
import { useSettingsStore } from '@/stores/settings'
import { useSigXorSettingsStore } from '@/stores/sigxorSettings'

const route = useRoute()
const router = useRouter()
const settings = useSettingsStore()
const sigxor = useSigXorSettingsStore()

const tabs = ['general', 'hotkeys', 'voice', 'service'] as const
const initial = typeof route.query.tab === 'string' && tabs.includes(route.query.tab as typeof tabs[number])
  ? route.query.tab as typeof tabs[number]
  : 'general'
const activeTab = ref<typeof tabs[number]>(initial)
const saving = ref(false)

watch(activeTab, (tab) => {
  void router.replace({ path: '/settings', query: { tab } })
})

onMounted(async () => {
  if (!settings.config)
    await settings.load()
  if (!sigxor.settings)
    await sigxor.load()
})

async function saveAll() {
  saving.value = true
  try {
    const results = await Promise.all([
      settings.save(true),
      settings.saveHotkeys(true),
      sigxor.save(true),
    ])
    const failure = results.find((result) => result && !result.ok)
    if (failure) {
      ElMessage.warning(failure.message || '部分设置保存失败')
    } else {
      ElMessage.success('设置已保存')
    }
  } finally {
    saving.value = false
  }
}

async function openLegacySettings() {
  try {
    const result = await rpc.invoke('legacy.openSettings')
    if (!result.ok) ElMessage.warning(result.message)
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}
</script>

<template>
  <section class="settings-page" data-testid="settings-page">
    <header class="page-header">
      <div>
        <h1>设置</h1>
        <p>常规、快捷键、语音与截屏、服务与模型。所有改动保存后立即生效。</p>
      </div>
      <div class="page-actions">
        <el-button @click="openLegacySettings">打开旧设置窗口</el-button>
        <el-button
          type="primary"
          :loading="saving"
          data-testid="settings-save"
          @click="saveAll"
        >
          保存设置
        </el-button>
      </div>
    </header>

    <el-alert v-if="settings.error" type="error" :title="settings.error" show-icon :closable="false" />

    <el-tabs v-model="activeTab" class="settings-tabs">
      <el-tab-pane label="常规" name="general" lazy>
        <GeneralTab />
      </el-tab-pane>
      <el-tab-pane label="快捷键" name="hotkeys" lazy>
        <HotkeysTab />
      </el-tab-pane>
      <el-tab-pane label="语音与截屏" name="voice" lazy>
        <VoiceTab />
      </el-tab-pane>
      <el-tab-pane label="服务与模型" name="service" lazy>
        <ServiceTab v-if="activeTab === 'service'" />
      </el-tab-pane>
    </el-tabs>
  </section>
</template>

<style scoped>
.settings-page {
  display: flex;
  flex-direction: column;
  gap: 14px;
  max-width: 1080px;
  margin: 0 auto;
}

.page-header {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 20px;
}

.page-header h1 {
  margin: 0 0 6px;
  font-size: 22px;
  font-weight: 650;
}

.page-header p {
  margin: 0;
  color: var(--text-secondary);
}

.page-actions {
  display: flex;
  gap: 8px;
}

.settings-tabs :deep(.el-tabs__header) {
  margin-bottom: 16px;
}

.settings-tabs :deep(.el-tabs__item) {
  height: 36px;
  font-size: 13px;
}

.settings-tabs :deep(.el-tabs__nav-wrap::after) {
  height: 1px;
  background: var(--border);
}
</style>
