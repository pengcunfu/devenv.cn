<script setup lang="ts">
import { computed } from 'vue'
import { useRoute, useRouter } from 'vue-router'

const route = useRoute()
const router = useRouter()

const current = computed(() => (route.path === '/lava' ? 'lava' : route.path === '/devenv' ? 'devenv' : ''))

function openWorkspace(id: 'devenv' | 'lava') {
  void router.push(`/${id}`)
}
</script>

<template>
  <div class="workspace-toolbar" data-testid="workspace-toolbar">
    <div class="workspace-switch">
      <button
        type="button"
        class="workspace-button"
        :class="{ active: current === 'devenv' }"
        data-testid="workspace-devenv"
        @click="openWorkspace('devenv')"
      >
        开发环境
      </button>
      <button
        type="button"
        class="workspace-button"
        :class="{ active: current === 'lava' }"
        data-testid="workspace-lava"
        @click="openWorkspace('lava')"
      >
        熔岩环境
      </button>
    </div>

    <div class="workspace-meta">
      <span class="workspace-hint">P0 单页壳 · 工具路由化</span>
      <el-tag size="small" effect="plain" type="info">Vue + Element Plus</el-tag>
    </div>
  </div>
</template>

<style scoped>
.workspace-toolbar {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  height: 46px;
  padding: 0 14px;
  border-bottom: 1px solid var(--border);
  background: var(--surface-alt);
}

.workspace-switch {
  display: flex;
  gap: 4px;
}

.workspace-button {
  height: 32px;
  padding: 0 18px;
  border: 1px solid transparent;
  border-radius: 999px;
  background: transparent;
  color: var(--text-secondary);
  font: inherit;
  font-size: 13px;
  cursor: default;
}

.workspace-button:hover {
  background: var(--hover);
  color: var(--text);
}

.workspace-button.active {
  border-color: var(--accent-soft-border);
  background: var(--accent-soft);
  color: var(--accent);
}

.workspace-meta {
  display: flex;
  align-items: center;
  gap: 10px;
}

.workspace-hint {
  color: var(--text-muted);
  font-size: 12px;
}
</style>
