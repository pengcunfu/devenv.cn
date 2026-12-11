<script setup lang="ts">
import { ElMessage } from 'element-plus'
import { useRouter } from 'vue-router'
import { rpc } from '@/bridge/rpc'
import type { CatalogItem } from '@/bridge/contracts'
import { useCatalogStore } from '@/stores/catalog'

const router = useRouter()
const catalog = useCatalogStore()

async function run(item: CatalogItem) {
  try {
    if (item.action === 'route' && item.route) {
      await router.push(item.route)
      return
    }

    if (item.action === 'system') {
      const result = await rpc.invoke('system.run', { key: item.id })
      result.ok ? ElMessage.success(result.message || `已运行 ${item.title}`) : ElMessage.warning(result.message)
      return
    }

    if (item.action === 'translator') {
      await rpc.invoke('translator.open', { text: '' })
      return
    }

    if (item.action === 'clipboard') {
      await rpc.invoke('clipboard.open')
      return
    }

    if (item.action === 'tool') {
      const result = await rpc.invoke('tool.open', { id: item.id })
      if (result.ok) {
        ElMessage.success(result.message || `已打开 ${item.title}`)
      } else {
        ElMessage.info(`${item.title} 尚未迁移，先打开占位页`)
        await router.push(`/tools/${item.id}`)
      }
      return
    }

    await router.push(`/tools/${item.id}`)
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}
</script>

<template>
  <nav class="menu-bar" data-testid="menu-bar">
    <div class="menu-left">
      <el-dropdown
        v-for="group in catalog.groups"
        :key="group.id"
        trigger="click"
        placement="bottom-start"
        @command="run"
      >
        <button class="menu-title" type="button" :data-menu-group="group.id">
          {{ group.title }}
        </button>
        <template #dropdown>
          <el-dropdown-menu class="menu-popup">
            <template v-for="category in group.categories" :key="category.name">
              <el-dropdown-item disabled class="menu-category">{{ category.name }}</el-dropdown-item>
              <el-dropdown-item
                v-for="item in category.items"
                :key="item.id"
                :command="item"
                class="menu-item"
              >
                <span class="menu-glyph" :style="{ color: item.color }">
                  {{ item.glyph || '•' }}
                </span>
                <span class="menu-text">
                  <span class="menu-label">{{ item.title }}</span>
                  <span v-if="item.description" class="menu-description">{{ item.description }}</span>
                </span>
              </el-dropdown-item>
            </template>
          </el-dropdown-menu>
        </template>
      </el-dropdown>
    </div>

    <div class="menu-right">
      <button class="menu-title" type="button" data-testid="menu-settings" @click="router.push('/settings')">
        设置
      </button>
      <button class="menu-title" type="button" data-testid="menu-help" @click="router.push('/about')">
        帮助
      </button>
    </div>
  </nav>
</template>

<style scoped>
.menu-bar {
  display: flex;
  align-items: center;
  justify-content: space-between;
  height: 38px;
  padding: 0 10px;
  border-bottom: 1px solid var(--border);
  background: var(--surface);
  user-select: none;
}

.menu-left,
.menu-right {
  display: flex;
  align-items: center;
  gap: 2px;
}

.menu-title {
  height: 30px;
  padding: 0 11px;
  border: 0;
  border-radius: 6px;
  background: transparent;
  color: var(--text);
  font: inherit;
  font-size: 13px;
  cursor: default;
}

.menu-title:hover {
  background: var(--hover);
}

.menu-glyph {
  flex-shrink: 0;
  width: 18px;
  margin-right: 8px;
  font-family: 'Segoe MDL2 Assets', 'Segoe Fluent Icons', sans-serif;
  font-size: 14px;
  text-align: center;
}

.menu-text {
  display: flex;
  flex-direction: column;
  min-width: 0;
}

.menu-label {
  overflow: hidden;
  font-size: 13px;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.menu-description {
  overflow: hidden;
  color: var(--text-muted);
  font-size: 11px;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.menu-popup :deep(.menu-category) {
  grid-column: 1 / -1;
  margin-top: 4px;
  color: var(--text-muted) !important;
  font-size: 11px !important;
  letter-spacing: 0.04em;
  text-transform: uppercase;
}

.menu-popup {
  display: grid;
  grid-template-columns: repeat(3, minmax(190px, 1fr));
  gap: 1px 4px;
  min-width: 620px;
  max-width: min(960px, calc(100vw - 24px));
  max-height: min(70vh, 640px);
  overflow-y: auto;
  padding: 8px;
}

.menu-popup :deep(.menu-item) {
  display: flex;
  align-items: center;
  min-width: 0;
  height: auto;
  min-height: 42px;
  padding: 5px 8px !important;
  border-radius: 6px;
}
</style>
