<script setup lang="ts">
import { ElMessage } from 'element-plus'
import { useRoute } from 'vue-router'
import { rpc } from '@/bridge/rpc'
import { useAppStore } from '@/stores/app'
import { useCatalogStore } from '@/stores/catalog'

const app = useAppStore()
const catalog = useCatalogStore()
const route = useRoute()

async function toggleTheme(value: string | number | boolean) {
  try {
    await app.setTheme(Boolean(value))
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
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
  <footer class="status-bar" data-testid="status-bar">
    <div class="status-left">
      <span class="status-dot" :class="{ online: app.ready }" />
      <span>{{ app.ready ? 'Bridge 已连接' : 'Bridge 连接中…' }}</span>
      <span class="status-separator">·</span>
      <span>{{ route.path }}</span>
      <span class="status-separator">·</span>
      <span>{{ catalog.toolCount }} 个工具</span>
    </div>

    <div class="status-right">
      <el-button size="small" text @click="openLegacySettings">旧设置窗口</el-button>
      <span class="status-separator">·</span>
      <span>v{{ app.version }}</span>
      <span class="status-separator">·</span>
      <span data-testid="theme-toggle">
        <el-switch
          size="small"
          :model-value="app.isDark"
          inline-prompt
          active-text="深"
          inactive-text="浅"
          @change="toggleTheme"
        />
      </span>
    </div>
  </footer>
</template>

<style scoped>
.status-bar {
  display: flex;
  align-items: center;
  justify-content: space-between;
  height: 30px;
  padding: 0 12px;
  border-top: 1px solid var(--border);
  background: var(--surface-alt);
  color: var(--text-muted);
  font-size: 12px;
  user-select: none;
}

.status-left,
.status-right {
  display: flex;
  align-items: center;
  gap: 8px;
}

.status-dot {
  width: 7px;
  height: 7px;
  border-radius: 50%;
  background: var(--text-muted);
}

.status-dot.online {
  background: var(--success);
}

.status-separator {
  color: var(--border-strong);
}
</style>
