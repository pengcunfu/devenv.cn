<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { ElMessage } from 'element-plus'
import ToolPage from '@/components/tools/ToolPage.vue'
import { rpc } from '@/bridge/rpc'
import type {
  ContextMenuCustomList,
  ContextMenuEntry,
  ContextMenuListItem,
  ContextMenuStatus,
  SystemContextMenuEntry,
} from '@/bridge/contracts'
import { confirmAction, copyText } from '@/utils/tools'

const activeTab = ref<'system' | 'custom' | 'win11'>('system')
const status = ref<ContextMenuStatus | null>(null)
const systemEntries = ref<SystemContextMenuEntry[]>([])
const scopeFilter = ref('全部')
const custom = ref<ContextMenuCustomList | null>(null)
const selectedIndex = ref(-1)
const busy = ref(false)

const form = reactive<ContextMenuEntry>({
  name: '',
  root: '',
  path: '',
  forFiles: true,
  forDirectories: true,
  forDesktop: true,
  forDirectoryBackground: false,
})

const scopeFilters = ['全部', '文件', '文件夹', '文件夹空白处', '桌面', '文件与文件夹']
const filteredSystemEntries = computed(() =>
  scopeFilter.value === '全部'
    ? systemEntries.value
    : systemEntries.value.filter((item) => item.scopeText === scopeFilter.value),
)

async function loadStatus() {
  try {
    status.value = await rpc.invoke('contextmenu.status')
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function loadSystem() {
  try {
    systemEntries.value = await rpc.invoke('contextmenu.system.list')
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function loadCustom() {
  try {
    custom.value = await rpc.invoke('contextmenu.custom.list')
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function reloadAll() {
  await Promise.all([loadStatus(), loadSystem(), loadCustom()])
}

async function toggleSystem(item: SystemContextMenuEntry) {
  if (!item.canToggle) {
    ElMessage.warning('该项由系统隐藏或系统策略控制，无法在这里切换')
    return
  }
  try {
    const result = await rpc.invoke('contextmenu.system.toggle', { item, enabled: !item.enabled })
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    await loadSystem()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function deleteSystem(item: SystemContextMenuEntry) {
  const warning =
    `删除「${item.name}」？\n\n作用域：${item.scopeText}\n类型：${item.kind}\n注册表：${item.registryPath}\n\n` +
    '删除后菜单入口会消失；如需恢复可双击备份的 .reg 文件。' +
    (item.source === 'HKLM' ? '\n\n这是系统级（HKLM）项，可能弹出 UAC。' : '')
  if (!await confirmAction(warning, '删除已有菜单项'))
    return

  busy.value = true
  try {
    const result = await rpc.invoke('contextmenu.system.delete', { item })
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    await loadSystem()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  } finally {
    busy.value = false
  }
}

function selectCustom(item: ContextMenuListItem) {
  selectedIndex.value = item.index
  form.name = item.name
  form.root = item.root
  form.path = item.path
  form.forFiles = item.forFiles
  form.forDirectories = item.forDirectories
  form.forDesktop = item.forDesktop
  form.forDirectoryBackground = item.forDirectoryBackground
}

function newCustom() {
  selectedIndex.value = -1
  form.name = '新菜单项'
  form.root = ''
  form.path = ''
  form.forFiles = true
  form.forDirectories = true
  form.forDesktop = true
  form.forDirectoryBackground = false
}

async function pickProgram() {
  try {
    const result = await rpc.invoke('dialog.pickFiles', { filter: '可执行文件 (*.exe)|*.exe|所有文件|*.*' })
    if (result.paths.length === 0) return
    form.path = result.paths[0]
    if (!form.name.trim()) {
      const name = result.paths[0].split(/[\\/]/).pop()?.replace(/\.exe$/i, '') ?? ''
      form.name = name
    }
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function saveCustom(apply: boolean) {
  if (!form.name.trim() || !form.path.trim()) {
    ElMessage.warning('请填写菜单名称与程序路径')
    return
  }
  if (!form.forFiles && !form.forDirectories && !form.forDesktop && !form.forDirectoryBackground) {
    ElMessage.warning('至少选择一个作用域')
    return
  }

  busy.value = true
  try {
    const result = await rpc.invoke('contextmenu.custom.save', {
      entry: { ...form },
      index: selectedIndex.value,
      apply,
    })
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    if (result.ok) {
      await reloadAll()
      if (custom.value) {
        const restored = custom.value.items.find((item) => item.root === form.root)
        if (restored) selectCustom(restored)
        else selectedIndex.value = -1
      }
    }
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  } finally {
    busy.value = false
  }
}

async function deleteCustom(item: ContextMenuListItem) {
  if (!await confirmAction(`删除「${item.name}」并从注册表移除？`, '删除自定义项'))
    return
  busy.value = true
  try {
    const result = await rpc.invoke('contextmenu.custom.delete', { index: item.index })
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    selectedIndex.value = -1
    await reloadAll()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  } finally {
    busy.value = false
  }
}

async function setWin11(classic: boolean) {
  if (!await confirmAction(classic ? '切换为 Win10 风格完整二级菜单？资源管理器会重启。' : '恢复 Win11 默认一级菜单？资源管理器会重启。'))
    return
  busy.value = true
  try {
    const result = await rpc.invoke('contextmenu.win11', { classic })
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    await loadStatus()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  } finally {
    busy.value = false
  }
}

async function openBackups() {
  try {
    const result = await rpc.invoke('contextmenu.backups')
    if (!result.ok) ElMessage.warning(result.message)
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

onMounted(reloadAll)
</script>

<template>
  <ToolPage
    title="右键菜单管理"
    description="管理资源管理器右键菜单：已有菜单的启用 / 禁用 / 删除，自定义「用 XXX 打开」项，以及 Win11 一级 / 二级菜单形态。"
    test-id="tool-context-menu"
  >
    <el-card v-if="status" shadow="never" class="tool-card">
      <div class="status-row">
        <el-tag size="small" effect="plain" :type="status.isAdmin ? 'success' : 'info'">
          {{ status.isAdmin ? '管理员权限' : '普通权限' }}
        </el-tag>
        <span class="field-hint">{{ status.win11Status }}</span>
        <span class="field-hint">配置：{{ status.configPath }}</span>
        <el-button size="small" text @click="openBackups">打开备份目录</el-button>
      </div>
    </el-card>

    <el-tabs v-model="activeTab">
      <el-tab-pane label="已有菜单" name="system">
        <div data-testid="contextmenu-system-tab">
          <el-card shadow="never" class="tool-card">
            <div class="filter-row">
              <span class="field-hint">作用域</span>
              <el-select v-model="scopeFilter" style="width: 180px">
                <el-option v-for="item in scopeFilters" :key="item" :value="item" :label="item" />
              </el-select>
              <el-button :loading="busy" @click="loadSystem">刷新</el-button>
              <span class="field-hint">共 {{ filteredSystemEntries.length }} / {{ systemEntries.length }} 项</span>
            </div>
          </el-card>

          <el-card shadow="never" class="tool-card">
            <el-table :data="filteredSystemEntries" size="small" height="430">
              <el-table-column prop="name" label="名称" width="190" show-overflow-tooltip />
              <el-table-column prop="scopeText" label="作用域" width="120" />
              <el-table-column prop="kind" label="类型" width="100" />
              <el-table-column prop="source" label="来源" width="80" />
              <el-table-column label="状态" width="100">
                <template #default="{ row }">
                  <el-tag size="small" effect="plain" :type="row.enabled ? 'success' : 'info'">{{ row.statusText }}</el-tag>
                </template>
              </el-table-column>
              <el-table-column prop="note" label="说明" min-width="180" show-overflow-tooltip />
              <el-table-column label="操作" width="220" fixed="right">
                <template #default="{ row }">
                  <el-button size="small" text :disabled="!row.canToggle" @click="toggleSystem(row)">
                    {{ row.enabled ? '禁用' : '启用' }}
                  </el-button>
                  <el-button size="small" text @click="copyText(row.registryPath)">复制路径</el-button>
                  <el-button size="small" text type="danger" :disabled="busy" @click="deleteSystem(row)">删除</el-button>
                </template>
              </el-table-column>
            </el-table>
          </el-card>
        </div>
      </el-tab-pane>

      <el-tab-pane label="自定义项" name="custom">
        <div data-testid="contextmenu-custom-tab">
          <div class="custom-grid">
            <el-card shadow="never" class="tool-card">
              <template #header>
                <div class="card-header">
                  <span>配置（{{ custom?.items.length ?? 0 }}）</span>
                  <el-button size="small" type="primary" @click="newCustom">新建</el-button>
                </div>
              </template>
              <div
                v-for="item in custom?.items ?? []"
                :key="item.index"
                class="custom-item"
                :class="{ active: selectedIndex === item.index }"
                @click="selectCustom(item)"
              >
                <div class="custom-name">{{ item.name }}</div>
                <div class="field-hint">{{ item.scopeText }} · {{ item.enabled ? '已启用' : '未写入' }}</div>
                <el-button
                  size="small"
                  text
                  type="danger"
                  :disabled="busy"
                  @click.stop="deleteCustom(item)"
                >
                  删除
                </el-button>
              </div>
              <div v-if="(custom?.items.length ?? 0) === 0" class="empty">还没有自定义右键菜单项</div>
            </el-card>

            <el-card shadow="never" class="tool-card">
              <template #header><span>{{ selectedIndex < 0 ? '新建菜单项' : '编辑菜单项' }}</span></template>
              <el-form label-width="120px" label-position="left">
                <el-form-item label="菜单名称">
                  <el-input v-model="form.name" />
                </el-form-item>
                <el-form-item label="注册表键名">
                  <el-input v-model="form.root" placeholder="留空自动生成" />
                </el-form-item>
                <el-form-item label="程序路径">
                  <div class="path-row">
                    <el-input v-model="form.path" />
                    <el-button @click="pickProgram">选择程序</el-button>
                  </div>
                </el-form-item>
                <el-form-item label="作用域">
                  <div class="checks">
                    <el-checkbox v-model="form.forFiles">文件</el-checkbox>
                    <el-checkbox v-model="form.forDirectories">文件夹</el-checkbox>
                    <el-checkbox v-model="form.forDirectoryBackground">文件夹空白处</el-checkbox>
                    <el-checkbox v-model="form.forDesktop">桌面</el-checkbox>
                  </div>
                </el-form-item>
              </el-form>

              <div class="actions">
                <el-button :loading="busy" @click="saveCustom(false)">保存配置</el-button>
                <el-button type="primary" :loading="busy" data-testid="contextmenu-apply" @click="saveCustom(true)">保存并写入注册表</el-button>
                <span v-if="custom" class="field-hint">
                  {{ custom.isAdmin ? '当前有管理员权限，直接写入' : '普通权限，写入时可能弹出 UAC' }}
                </span>
              </div>
            </el-card>
          </div>
        </div>
      </el-tab-pane>

      <el-tab-pane label="Win11 菜单" name="win11">
        <div data-testid="contextmenu-win11-tab">
          <el-card shadow="never" class="tool-card">
            <el-alert
              :type="status?.isWindows11 ? 'info' : 'warning'"
              :closable="false"
              show-icon
              :title="status?.win11Status ?? '正在读取…'"
              :description="status?.isWindows11 ? '切换后资源管理器会重启。' : '当前系统不是 Windows 11，此功能不适用。'"
            />
            <div class="actions">
              <el-button
                type="primary"
                :loading="busy"
                :disabled="!status?.isWindows11 || status?.isClassic"
                @click="setWin11(true)"
              >
                使用完整二级菜单
              </el-button>
              <el-button
                :loading="busy"
                :disabled="!status?.isWindows11 || !status?.isClassic"
                @click="setWin11(false)"
              >
                恢复 Win11 默认一级菜单
              </el-button>
              <el-button @click="openBackups">打开备份目录</el-button>
            </div>
          </el-card>
        </div>
      </el-tab-pane>
    </el-tabs>
  </ToolPage>
</template>

<style scoped>
.tool-card {
  border-radius: var(--radius);
  margin-bottom: 12px;
}

.status-row,
.filter-row,
.path-row,
.actions {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 10px;
}

.field-hint {
  color: var(--text-muted);
  font-size: 12px;
}

.custom-grid {
  display: grid;
  grid-template-columns: minmax(0, 0.9fr) minmax(0, 1.1fr);
  gap: 14px;
}

.card-header {
  display: flex;
  align-items: center;
  justify-content: space-between;
}

.custom-item {
  position: relative;
  padding: 10px 12px;
  border: 1px solid var(--border);
  border-radius: var(--radius-sm);
  cursor: pointer;
}

.custom-item + .custom-item {
  margin-top: 8px;
}

.custom-item.active {
  border-color: var(--accent);
  background: var(--accent-soft);
}

.custom-name {
  font-weight: 600;
}

.checks {
  display: flex;
  flex-wrap: wrap;
  gap: 4px 16px;
}

.empty {
  padding: 24px;
  color: var(--text-muted);
  text-align: center;
}

@media (max-width: 1000px) {
  .custom-grid {
    grid-template-columns: 1fr;
  }
}
</style>
