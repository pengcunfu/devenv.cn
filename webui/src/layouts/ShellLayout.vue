<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted } from 'vue'
import { useRoute } from 'vue-router'
import MenuBar from '@/components/chrome/MenuBar.vue'
import WorkspaceToolbar from '@/components/chrome/WorkspaceToolbar.vue'
import StatusBar from '@/components/chrome/StatusBar.vue'
import { rpc } from '@/bridge/rpc'
import { useAppStore } from '@/stores/app'

const app = useAppStore()
const route = useRoute()
const isPreview = computed(() => route.path === '/preview')

function isPopupOpen() {
  return Array.from(document.querySelectorAll('.el-popper')).some(
    (element) => element.getClientRects().length > 0,
  )
}

function onKeydown(event: KeyboardEvent) {
  if (event.key !== 'Escape' || event.isComposing || isPreview.value)
    return

  // 让 Element Plus 先关自己的下拉 / 对话框；没有弹层时才收起主窗口。
  if (isPopupOpen() || document.querySelector('.el-overlay'))
    return

  void rpc.invoke('window.hide').catch(() => {})
}

onMounted(() => window.addEventListener('keydown', onKeydown))
onBeforeUnmount(() => window.removeEventListener('keydown', onKeydown))
</script>

<template>
  <div v-if="isPreview" class="preview-shell">
    <router-view />
  </div>
  <div v-else class="shell" :data-app-ready="app.ready">
    <MenuBar />
    <WorkspaceToolbar />
    <main class="shell-content">
      <el-alert
        v-if="app.error"
        class="shell-error"
        :title="app.error"
        type="error"
        show-icon
        :closable="false"
      />
      <router-view v-slot="{ Component }">
        <keep-alive>
          <component :is="Component" :key="route.path" />
        </keep-alive>
      </router-view>
    </main>
    <StatusBar />
  </div>
</template>

<style scoped>
.shell,
.preview-shell {
  display: flex;
  flex-direction: column;
  height: 100vh;
  min-height: 0;
  background: var(--app-bg);
  color: var(--text);
}

.shell-content {
  flex: 1;
  min-height: 0;
  overflow: auto;
  padding: 18px 22px 22px;
}

.shell-error {
  margin-bottom: 14px;
}
</style>
