<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref } from 'vue'
import { ElMessage } from 'element-plus'
import { useRouter } from 'vue-router'
import { rpc } from '@/bridge/rpc'
import type { CatalogItem } from '@/bridge/contracts'
import { useCatalogStore } from '@/stores/catalog'

const router = useRouter()
const catalog = useCatalogStore()

const maximized = ref(false)
let unsubscribeState: (() => void) | undefined

function minimizeWindow() {
  void rpc.invoke('window.minimize').catch(() => {})
}

function closeWindow() {
  void rpc.invoke('window.close').catch(() => {})
}

async function toggleMaximizeWindow() {
  try {
    const result = await rpc.invoke('window.toggleMaximize')
    maximized.value = result.maximized
  } catch {
    // 宿主未就绪时忽略
  }
}

/** 标题栏拖拽交给宿主走系统移动循环，支持贴边与最大化还原。 */
const windowDrag = { armed: false, startX: 0, startY: 0 }

function startWindowDrag(event: PointerEvent) {
  if (event.button !== 0) return
  const target = event.target as HTMLElement | null
  if (target?.closest('button, a, input, textarea, select')) return
  windowDrag.armed = true
  windowDrag.startX = event.clientX
  windowDrag.startY = event.clientY
  window.addEventListener('pointermove', onWindowDragMove)
  window.addEventListener('pointerup', endWindowDrag)
  window.addEventListener('pointercancel', endWindowDrag)
}

/** 确实拖动后才进入系统移动循环，避免单纯点击菜单栏时卡在拖动态。 */
function onWindowDragMove(event: PointerEvent) {
  if (!windowDrag.armed) return
  if (Math.abs(event.clientX - windowDrag.startX) < 4
    && Math.abs(event.clientY - windowDrag.startY) < 4)
    return
  endWindowDrag()
  void rpc.invoke('window.drag').catch(() => {})
}

function endWindowDrag() {
  windowDrag.armed = false
  window.removeEventListener('pointermove', onWindowDragMove)
  window.removeEventListener('pointerup', endWindowDrag)
  window.removeEventListener('pointercancel', endWindowDrag)
}

/** 双击标题栏空白处切换最大化，与原生标题栏一致。 */
function onTitlebarDoubleClick(event: MouseEvent) {
  const target = event.target as HTMLElement | null
  if (target?.closest('button, a, input, textarea, select, .menu-left, .menu-right')) return
  void toggleMaximizeWindow()
}

onMounted(async () => {
  unsubscribeState = rpc.on('window.stateChanged', (payload) => {
    maximized.value = payload.maximized
  })
  try {
    const state = await rpc.invoke('window.state')
    maximized.value = state.maximized
  } catch {
    // 旧宿主没有该方法时按还原状态处理
  }
})

onBeforeUnmount(() => {
  unsubscribeState?.()
  endWindowDrag()
})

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
  <nav
    class="menu-bar"
    data-testid="menu-bar"
    @pointerdown="startWindowDrag"
    @dblclick="onTitlebarDoubleClick"
  >
    <div class="app-brand" data-testid="app-brand" title="燧岚开发盒子">
      <svg class="app-logo" viewBox="0 0 64 64" aria-hidden="true">
        <rect width="64" height="64" rx="15" fill="var(--brand-mark)" />
        <path
          d="M16 20 30 32 16 44"
          fill="none"
          stroke="var(--brand-mark-foreground)"
          stroke-width="6.2"
          stroke-linecap="round"
          stroke-linejoin="round"
        />
        <path
          d="M36 44h12"
          fill="none"
          stroke="var(--brand-mark-accent)"
          stroke-width="6.2"
          stroke-linecap="round"
        />
      </svg>
      <span class="app-title">燧岚开发盒子</span>
    </div>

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

      <span class="window-controls" data-testid="app-window-controls">
        <button
          class="window-control"
          type="button"
          title="最小化"
          aria-label="最小化"
          @click="minimizeWindow"
        >
          <svg viewBox="0 0 10 10" aria-hidden="true"><path d="M2 5h6" /></svg>
        </button>
        <button
          class="window-control"
          type="button"
          :title="maximized ? '还原' : '最大化'"
          :aria-label="maximized ? '还原' : '最大化'"
          @click="toggleMaximizeWindow"
        >
          <svg v-if="maximized" viewBox="0 0 10 10" aria-hidden="true">
            <rect x="1.5" y="3" width="5" height="5" />
            <path d="M4 3V1.5h4.5V6H8" />
          </svg>
          <svg v-else viewBox="0 0 10 10" aria-hidden="true">
            <rect x="2" y="2" width="6" height="6" />
          </svg>
        </button>
        <button
          class="window-control window-control--close"
          type="button"
          title="关闭"
          aria-label="关闭"
          @click="closeWindow"
        >
          <svg viewBox="0 0 10 10" aria-hidden="true"><path d="M2.5 2.5l5 5M7.5 2.5l-5 5" /></svg>
        </button>
      </span>
    </div>
  </nav>
</template>

<style scoped>
.menu-bar {
  display: flex;
  flex-wrap: nowrap;
  align-items: center;
  gap: 6px;
  height: 38px;
  padding: 0 0 0 10px;
  border-bottom: 1px solid var(--border);
  background: var(--surface);
  user-select: none;
}

.app-brand {
  display: flex;
  flex-shrink: 0;
  align-items: center;
  gap: 8px;
  padding-right: 4px;
  color: var(--text);
}

.app-logo {
  flex-shrink: 0;
  width: 20px;
  height: 20px;
}

.app-title {
  font-size: 13px;
  font-weight: 600;
  white-space: nowrap;
}

.menu-left,
.menu-right {
  display: flex;
  align-items: center;
  gap: 2px;
}

.menu-left {
  flex: 1;
  min-width: 0;
}

.menu-right {
  flex-shrink: 0;
  align-self: stretch;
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

.window-controls {
  display: inline-flex;
  align-self: stretch;
  margin-left: 4px;
}

.window-control {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 46px;
  height: 100%;
  padding: 0;
  border: 0;
  border-radius: 0;
  background: transparent;
  color: var(--text-secondary, var(--text));
  cursor: default;
}

.window-control svg {
  width: 10px;
  height: 10px;
  fill: none;
  stroke: currentColor;
  stroke-width: 1;
  stroke-linecap: round;
  stroke-linejoin: round;
}

.window-control:hover {
  background: var(--hover);
  color: var(--text);
}

.window-control--close:hover {
  background: var(--danger);
  color: var(--on-accent);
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
