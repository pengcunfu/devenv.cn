<script setup lang="ts">
import { ref } from 'vue'
import { useRouter } from 'vue-router'
import { ElMessage } from 'element-plus'
import { rpc } from '@/bridge/rpc'
import { useAppStore } from '@/stores/app'
import { useCatalogStore } from '@/stores/catalog'

const router = useRouter()
const app = useAppStore()
const catalog = useCatalogStore()
const pong = ref('未测试')

async function ping() {
  try {
    const result = await rpc.invoke('app.ping', { value: 'pong' })
    pong.value = `${result.value} @ ${new Date(result.at).toLocaleTimeString()}`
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

async function openLegacyTool() {
  try {
    const result = await rpc.invoke('tool.open', { id: 'network' })
    result.ok ? ElMessage.success(result.message || '已打开网络监控') : ElMessage.warning(result.message)
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function openTranslator() {
  try {
    await rpc.invoke('translator.open', { text: '' })
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}
</script>

<template>
  <section class="home-page" data-testid="home-page">
    <div class="hero">
      <div>
        <div class="hero-kicker">P5 · 文件预览迁移</div>
        <h1>Vue + Element Plus 已经接管主窗口</h1>
        <p>
          当前页面运行在单个 WebView2 中，通过进程内 WebMessage JSON-RPC 调用
          <code>DevEnv.Core</code>。设置、21 个工具、开发环境、熔岩环境与剪贴板已经在这个窗口内路由切换。
        </p>
      </div>
      <el-tag :type="app.ready ? 'success' : 'warning'" effect="dark" size="large">
        {{ app.ready ? 'Bridge Ready' : 'Connecting' }}
      </el-tag>
    </div>

    <div class="stats">
      <div class="stat-card">
        <span class="stat-label">程序版本</span>
        <strong>v{{ app.version }}</strong>
      </div>
      <div class="stat-card">
        <span class="stat-label">工具目录</span>
        <strong>{{ catalog.toolCount }}</strong>
      </div>
      <div class="stat-card">
        <span class="stat-label">当前主题</span>
        <strong>{{ app.theme === 'dark' ? '深色' : '浅色' }}</strong>
      </div>
      <div class="stat-card">
        <span class="stat-label">Bridge 往返</span>
        <strong class="stat-small">{{ pong }}</strong>
      </div>
    </div>

    <div class="home-grid">
      <el-card shadow="never" class="home-card">
        <template #header>
          <div class="card-header">
            <span>快速入口</span>
            <el-tag size="small" effect="plain">P0</el-tag>
          </div>
        </template>
        <div class="quick-actions">
          <el-button type="primary" @click="router.push('/settings')">打开 Vue 设置页</el-button>
          <el-button @click="router.push('/devenv')">开发环境</el-button>
          <el-button @click="router.push('/lava')">熔岩环境</el-button>
          <el-button @click="openLegacySettings">打开旧设置窗口</el-button>
          <el-button @click="openLegacyTool">打开旧网络监控窗</el-button>
          <el-button @click="openTranslator">打开熔岩翻译</el-button>
          <el-button text @click="ping">测试 Bridge</el-button>
        </div>
      </el-card>

      <el-card shadow="never" class="home-card">
        <template #header>
          <div class="card-header"><span>已接入的 Bridge 方法</span></div>
        </template>
        <ul class="method-list">
          <li><code>app.ready</code><span>版本、主题、运行时</span></li>
          <li><code>catalog.get</code><span>系统工具 / 内置工具 / 实用工具</span></li>
          <li><code>settings.get</code><span>读取 data.json 常规设置</span></li>
          <li><code>settings.saveGeneral</code><span>保存托盘 / 自启 / 主题</span></li>
          <li><code>theme.set</code><span>立即切换深浅色</span></li>
          <li><code>tool.open</code><span>未迁移工具先开旧工具窗</span></li>
          <li><code>system.run</code><span>运行系统工具</span></li>
          <li><code>translator.open</code><span>打开独立翻译 WebView</span></li>
          <li><code>legacy.openSettings</code><span>新旧设置页对照</span></li>
        </ul>
      </el-card>
    </div>

    <el-alert
      type="info"
      :closable="false"
      show-icon
      title="P5 说明"
      description="目前已完成单窗口、单 WebView2、Bridge、主题、设置四页签、21 个工具、开发环境、熔岩环境、剪贴板与文件预览。Office 文档预览暂回退旧窗，P6 再做旧界面清理与 2.0 发布。"
    />
  </section>
</template>

<style scoped>
.home-page {
  display: flex;
  flex-direction: column;
  gap: 16px;
  max-width: 1180px;
  margin: 0 auto;
}

.hero {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 24px;
  padding: 22px 24px;
  border: 1px solid var(--border);
  border-radius: var(--radius);
  background:
    radial-gradient(circle at 100% 0%, var(--accent-soft), transparent 42%),
    var(--surface);
}

.hero h1 {
  margin: 6px 0 8px;
  font-size: 24px;
  font-weight: 650;
  letter-spacing: -0.01em;
}

.hero p {
  max-width: 780px;
  margin: 0;
  color: var(--text-secondary);
  line-height: 1.7;
}

.hero-kicker {
  color: var(--accent);
  font-size: 12px;
  font-weight: 600;
  letter-spacing: 0.08em;
  text-transform: uppercase;
}

.stats {
  display: grid;
  grid-template-columns: repeat(4, minmax(0, 1fr));
  gap: 12px;
}

.stat-card {
  display: flex;
  flex-direction: column;
  gap: 6px;
  padding: 16px 18px;
  border: 1px solid var(--border);
  border-radius: var(--radius);
  background: var(--surface);
}

.stat-label {
  color: var(--text-muted);
  font-size: 12px;
}

.stat-card strong {
  font-size: 20px;
  font-weight: 650;
}

.stat-small {
  font-size: 13px !important;
}

.home-grid {
  display: grid;
  grid-template-columns: minmax(0, 1.05fr) minmax(0, 0.95fr);
  gap: 14px;
}

.home-card {
  border-radius: var(--radius);
}

.card-header {
  display: flex;
  align-items: center;
  justify-content: space-between;
  font-weight: 600;
}

.quick-actions {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}

.method-list {
  display: grid;
  gap: 8px;
  margin: 0;
  padding: 0;
  list-style: none;
}

.method-list li {
  display: flex;
  align-items: baseline;
  justify-content: space-between;
  gap: 16px;
  padding-bottom: 8px;
  border-bottom: 1px dashed var(--border);
}

.method-list li:last-child {
  padding-bottom: 0;
  border-bottom: 0;
}

.method-list code {
  color: var(--accent);
  font-family: 'Cascadia Code', Consolas, monospace;
  font-size: 12px;
}

.method-list span {
  color: var(--text-muted);
  font-size: 12px;
  text-align: right;
}

@media (max-width: 900px) {
  .stats {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }

  .home-grid {
    grid-template-columns: 1fr;
  }
}
</style>
