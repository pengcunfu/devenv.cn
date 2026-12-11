<script setup lang="ts">
import { onBeforeUnmount, onMounted, reactive, ref } from 'vue'
import { ElMessage } from 'element-plus'
import { rpc } from '@/bridge/rpc'
import type {
  CatalogCategory,
  CatalogItem,
  CatalogVersion,
  DownloadListResult,
  InstalledEnvironment,
  LavaProcessItem,
  MirrorInfo,
  MirrorTestResult,
} from '@/bridge/contracts'
import { formatBytes } from '@/utils/tools'

const activeTab = ref('0')
const services = ref<LavaProcessItem[]>([])
const catalog = ref<CatalogCategory[]>([])
const downloads = ref<DownloadListResult | null>(null)
const mirrorInfo = ref<MirrorInfo | null>(null)
const mirrorTool = ref('Pip')
const mirrorTest = ref<MirrorTestResult | null>(null)
const scanResults = ref<InstalledEnvironment[]>([])
const message = ref('')
const busy = ref('')
const selectedVersions = reactive<Record<string, string>>({})
let timer: number | undefined

function keyOf(category: string, item: CatalogItem) {
  return `${category}/${item.name}`
}

function selectedVersion(key: string, item: CatalogItem): CatalogVersion | undefined {
  const version = selectedVersions[key] ?? item.versions[0]?.version ?? ''
  return item.versions.find((entry) => entry.version === version) ?? item.versions[0]
}

async function loadServices() {
  try {
    services.value = await rpc.invoke('lava.processes')
  } catch (error) {
    message.value = error instanceof Error ? error.message : String(error)
  }
}

async function loadDownloads() {
  try {
    downloads.value = await rpc.invoke('lava.downloads')
  } catch (error) {
    message.value = error instanceof Error ? error.message : String(error)
  }
}

async function loadCatalog() {
  if (catalog.value.length > 0) return
  try {
    catalog.value = await rpc.invoke('lava.catalog')
  } catch (error) {
    message.value = error instanceof Error ? error.message : String(error)
  }
}

async function loadMirrors() {
  try {
    mirrorInfo.value = await rpc.invoke('lava.mirrors', { tool: mirrorTool.value })
    mirrorTest.value = null
  } catch (error) {
    message.value = error instanceof Error ? error.message : String(error)
  }
}

async function startOrStop(item: LavaProcessItem) {
  busy.value = item.name
  try {
    const result = await rpc.invoke(item.canStop ? 'lava.stop' : 'lava.start', { name: item.name })
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    message.value = result.message
    await loadServices()
    await loadDownloads()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  } finally {
    busy.value = ''
  }
}

async function download(category: string, item: CatalogItem) {
  const key = keyOf(category, item)
  const version = selectedVersion(key, item)
  if (!version) return
  busy.value = key
  try {
    const result = await rpc.invoke('lava.startDownload', {
      url: version.url,
      fileName: version.fileName,
      softwareName: item.name,
      version: version.version,
    })
    result.ok ? ElMessage.success(`已开始下载 ${item.name} ${version.version}`) : ElMessage.warning(result.message)
    message.value = result.message
    activeTab.value = '2'
    await loadDownloads()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  } finally {
    busy.value = ''
  }
}

async function cancelDownload(id: string) {
  try {
    await rpc.invoke('lava.cancelDownload', { id })
    await loadDownloads()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function openDownloaded(id: string) {
  try {
    const result = await rpc.invoke('lava.openDownloaded', { id })
    if (!result.ok) ElMessage.warning(result.message)
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function clearDownloads(mode: 'completed' | 'failed' | 'all') {
  try {
    await rpc.invoke('lava.clearDownloads', { mode })
    await loadDownloads()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function testMirrors() {
  busy.value = 'mirror-test'
  try {
    const result = await rpc.invoke('lava.testMirrors', { tool: mirrorTool.value })
    mirrorTest.value = result.test
    if (result.test) {
      mirrorInfo.value = mirrorInfo.value
        ? { ...mirrorInfo.value, mirrors: result.test.mirrors }
        : mirrorInfo.value
    }
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  } finally {
    busy.value = ''
  }
}

async function configureMirror(key: string) {
  busy.value = key
  try {
    const result = await rpc.invoke('lava.configureMirror', { tool: mirrorTool.value, key })
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    await loadMirrors()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  } finally {
    busy.value = ''
  }
}

async function scan() {
  busy.value = 'scan'
  try {
    scanResults.value = await rpc.invoke('lava.scan')
    message.value = `扫描完成：${scanResults.value.length} 项`
  } catch (error) {
    message.value = error instanceof Error ? error.message : String(error)
    ElMessage.error(message.value)
  } finally {
    busy.value = ''
  }
}

async function openLava(action: string) {
  try {
    const result = await rpc.invokeAny(action) as { ok: boolean; message: string }
    if (!result.ok) ElMessage.warning(result.message)
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function changeMirrorTool() {
  await loadMirrors()
}

onMounted(() => {
  void loadServices()
  void loadDownloads()
  void loadCatalog()
  void loadMirrors()
  timer = window.setInterval(() => {
    void loadServices()
    void loadDownloads()
  }, 2000)
})

onBeforeUnmount(() => {
  if (timer) window.clearInterval(timer)
})
</script>

<template>
  <section class="lava-workspace" data-testid="lava-workspace">
    <header class="page-header">
      <div>
        <h1>熔岩环境</h1>
        <p>绿色版运行时、软件下载、下载历史、镜像配置、环境扫描与数据目录。</p>
      </div>
      <span class="field-hint">{{ message }}</span>
    </header>

    <el-tabs v-model="activeTab">
      <el-tab-pane label="服务" name="0">
        <el-card shadow="never" class="tool-card">
          <el-table :data="services" size="small" height="460">
            <el-table-column prop="displayName" label="服务" width="180" show-overflow-tooltip />
            <el-table-column label="状态" width="100">
              <template #default="{ row }">
                <el-tag size="small" effect="plain" :type="row.canStop ? 'success' : 'info'">{{ row.statusText }}</el-tag>
              </template>
            </el-table-column>
            <el-table-column prop="description" label="说明" min-width="240" show-overflow-tooltip />
            <el-table-column prop="processId" label="PID" width="90" />
            <el-table-column label="操作" width="220" fixed="right">
              <template #default="{ row }">
                <el-button
                  size="small"
                  :type="row.canStop ? 'warning' : 'success'"
                  :loading="busy === row.name"
                  :disabled="row.canStop ? !row.canStop : !row.canStart"
                  @click="startOrStop(row)"
                >
                  {{ row.canStop ? '停止' : '启动' }}
                </el-button>
                <el-button v-if="row.needsInstall" size="small" text @click="activeTab = '1'">去下载</el-button>
              </template>
            </el-table-column>
          </el-table>
        </el-card>
      </el-tab-pane>

      <el-tab-pane label="软件下载" name="1">
        <el-card shadow="never" class="tool-card">
          <el-collapse>
            <el-collapse-item v-for="category in catalog" :key="category.category" :title="category.category">
              <div v-for="item in category.items" :key="item.name" class="catalog-item">
                <div class="catalog-copy">
                  <div class="catalog-name">{{ item.name }}</div>
                  <div class="field-hint">{{ item.description }}</div>
                </div>
                <el-select v-model="selectedVersions[keyOf(category.category, item)]" style="width: 150px">
                  <el-option
                    v-for="version in item.versions"
                    :key="version.version"
                    :value="version.version"
                    :label="version.version"
                  />
                </el-select>
                <el-button
                  type="primary"
                  size="small"
                  :loading="busy === keyOf(category.category, item)"
                  @click="download(category.category, item)"
                >
                  下载
                </el-button>
              </div>
            </el-collapse-item>
          </el-collapse>
        </el-card>
      </el-tab-pane>

      <el-tab-pane label="下载" name="2">
        <el-card shadow="never" class="tool-card">
          <div class="toolbar">
            <span class="field-hint">
              共 {{ downloads?.stats.total ?? 0 }} 条 · 完成 {{ downloads?.stats.completed ?? 0 }} · 失败 {{ downloads?.stats.failed ?? 0 }} · 下载中 {{ downloads?.stats.downloading ?? 0 }} · {{ downloads?.stats.totalBytesText ?? '0 B' }}
            </span>
            <el-button size="small" @click="clearDownloads('completed')">清理已完成</el-button>
            <el-button size="small" @click="clearDownloads('failed')">清理失败</el-button>
            <el-button size="small" @click="clearDownloads('all')">全部清理</el-button>
          </div>
          <el-table :data="downloads?.items ?? []" size="small" height="480">
            <el-table-column prop="softwareName" label="软件" width="150" show-overflow-tooltip />
            <el-table-column prop="version" label="版本" width="100" />
            <el-table-column prop="statusText" label="状态" width="100" />
            <el-table-column label="进度" width="140">
              <template #default="{ row }">
                <el-progress :percentage="row.progress" :stroke-width="6" />
              </template>
            </el-table-column>
            <el-table-column prop="speedText" label="速度" width="100" />
            <el-table-column prop="sizeText" label="大小" width="150" />
            <el-table-column prop="startTime" label="开始时间" width="160" />
            <el-table-column label="操作" width="170" fixed="right">
              <template #default="{ row }">
                <el-button v-if="row.isActive" size="small" text type="danger" @click="cancelDownload(row.id)">取消</el-button>
                <el-button size="small" text :disabled="!row.canOpen" @click="openDownloaded(row.id)">打开</el-button>
              </template>
            </el-table-column>
          </el-table>
        </el-card>
      </el-tab-pane>

      <el-tab-pane label="镜像" name="4">
        <el-card shadow="never" class="tool-card">
          <div class="toolbar">
            <el-select v-model="mirrorTool" style="width: 160px" @change="changeMirrorTool">
              <el-option v-for="tool in mirrorInfo?.tools ?? []" :key="tool.key" :value="tool.key" :label="tool.label" />
            </el-select>
            <el-button :loading="busy === 'mirror-test'" @click="testMirrors">测速</el-button>
            <el-button @click="loadMirrors">刷新</el-button>
            <span class="field-hint">当前：{{ mirrorInfo?.current ?? '—' }}</span>
          </div>
          <el-table :data="mirrorInfo?.mirrors ?? []" size="small" height="420">
            <el-table-column prop="name" label="镜像" width="220" show-overflow-tooltip />
            <el-table-column prop="url" label="地址" min-width="320" show-overflow-tooltip />
            <el-table-column label="响应" width="100">
              <template #default="{ row }">{{ row.responseTimeMs != null ? `${Math.round(row.responseTimeMs)} ms` : '—' }}</template>
            </el-table-column>
            <el-table-column label="操作" width="110" fixed="right">
              <template #default="{ row }">
                <el-button size="small" :loading="busy === row.key" @click="configureMirror(row.key)">使用</el-button>
              </template>
            </el-table-column>
          </el-table>
          <el-alert
            v-if="mirrorTest?.recommended"
            type="success"
            :closable="false"
            show-icon
            class="mirror-hint"
            :title="`推荐：${mirrorTest.recommended.name}（${Math.round(mirrorTest.recommended.responseTimeMs ?? 0)} ms）`"
          />
        </el-card>
      </el-tab-pane>

      <el-tab-pane label="扫描" name="5">
        <el-card shadow="never" class="tool-card">
          <div class="toolbar">
            <el-button type="primary" :loading="busy === 'scan'" @click="scan">扫描已安装环境</el-button>
            <span class="field-hint">共 {{ scanResults.length }} 项</span>
          </div>
          <el-table :data="scanResults" size="small" height="440">
            <el-table-column prop="type" label="类型" width="130" />
            <el-table-column prop="name" label="名称" width="200" />
            <el-table-column prop="version" label="版本" width="140" />
            <el-table-column prop="path" label="路径" min-width="300" show-overflow-tooltip />
            <el-table-column label="PATH" width="80">
              <template #default="{ row }">
                <el-tag size="small" effect="plain" :type="row.isInPath ? 'success' : 'info'">{{ row.isInPath ? '是' : '否' }}</el-tag>
              </template>
            </el-table-column>
          </el-table>
        </el-card>
      </el-tab-pane>

      <el-tab-pane label="数据" name="3">
        <el-card shadow="never" class="tool-card">
          <div class="data-actions">
            <el-button @click="openLava('lava.openApps')">打开 apps 目录</el-button>
            <el-button @click="openLava('lava.openDataRoot')">打开数据根目录</el-button>
            <el-button @click="openLava('lava.openCache')">打开缓存目录</el-button>
            <el-button @click="openLava('lava.openMirrorsConfig')">打开镜像配置</el-button>
            <el-button @click="openLava('lava.openEnvironmentVariables')">环境变量</el-button>
          </div>
        </el-card>
      </el-tab-pane>
    </el-tabs>
  </section>
</template>

<style scoped>
.lava-workspace {
  display: flex;
  flex-direction: column;
  gap: 12px;
  max-width: 1180px;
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

.tool-card {
  border-radius: var(--radius);
}

.toolbar,
.data-actions {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
  margin-bottom: 10px;
}

.field-hint {
  color: var(--text-muted);
  font-size: 12px;
}

.catalog-item {
  display: flex;
  align-items: center;
  gap: 12px;
  padding: 10px 0;
  border-bottom: 1px dashed var(--border);
}

.catalog-copy {
  flex: 1;
  min-width: 0;
}

.catalog-name {
  font-weight: 600;
}

.mirror-hint {
  margin-top: 10px;
}
</style>
