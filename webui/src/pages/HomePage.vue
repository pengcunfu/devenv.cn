<script setup lang="ts">
import { useRouter } from 'vue-router'
import { ElMessage } from 'element-plus'
import { rpc } from '@/bridge/rpc'
import { useAppStore } from '@/stores/app'
import { useCatalogStore } from '@/stores/catalog'

const router = useRouter()
const app = useAppStore()
const catalog = useCatalogStore()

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
        <div class="hero-kicker">燧岚开发盒子</div>
        <h1>开发环境与常用工具，一个窗口搞定</h1>
        <p>
          在这里配置和启停开发服务、切换熔岩环境，也能直接打开网络监控、剪贴板、文件预览与熔岩翻译。
          26 个工具、设置与工作区都可以从顶部菜单进入。
        </p>
      </div>
      <el-tag :type="app.ready ? 'success' : 'warning'" effect="dark" size="large">
        {{ app.ready ? '已就绪' : '正在启动' }}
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
        <span class="stat-label">运行状态</span>
        <strong>{{ app.ready ? '正常' : '启动中' }}</strong>
      </div>
    </div>

    <div class="home-grid">
      <el-card shadow="never" class="home-card">
        <template #header>
          <div class="card-header"><span>快速入口</span></div>
        </template>
        <div class="quick-actions">
          <el-button type="primary" @click="router.push('/settings')">打开设置</el-button>
          <el-button @click="router.push('/devenv')">开发环境</el-button>
          <el-button @click="router.push('/lava')">熔岩环境</el-button>
          <el-button @click="router.push('/tools/network')">网络监控</el-button>
          <el-button @click="openTranslator">熔岩翻译</el-button>
          <el-button @click="router.push('/clipboard')">熔岩剪贴板</el-button>
        </div>
      </el-card>

      <el-card shadow="never" class="home-card">
        <template #header>
          <div class="card-header"><span>常用功能</span></div>
        </template>
        <ul class="feature-list">
          <li><span>开发环境</span><span>配置、启动与停止本地开发服务</span></li>
          <li><span>熔岩环境</span><span>绿色版进程、软件目录与镜像配置</span></li>
          <li><span>系统工具</span><span>常用 Windows 管理程序</span></li>
          <li><span>实用工具</span><span>文本、文件、图像与系统维护</span></li>
          <li><span>文件快速预览</span><span>资源管理器选中文件后按空格预览</span></li>
          <li><span>全局快捷键</span><span>在「设置 → 快捷键」查看与修改</span></li>
        </ul>
      </el-card>
    </div>

    <el-alert
      type="info"
      :closable="false"
      show-icon
      title="使用提示"
      description="主窗口收起后驻留托盘，可单击托盘图标或按全局热键重新打开；设置、快捷键与全部工具都从顶部菜单进入。"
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

.feature-list {
  display: grid;
  gap: 8px;
  margin: 0;
  padding: 0;
  list-style: none;
}

.feature-list li {
  display: flex;
  align-items: baseline;
  justify-content: space-between;
  gap: 16px;
  padding-bottom: 8px;
  border-bottom: 1px dashed var(--border);
}

.feature-list li:last-child {
  padding-bottom: 0;
  border-bottom: 0;
}

.feature-list span:first-child {
  color: var(--text);
  font-size: 13px;
  font-weight: 600;
}

.feature-list span:last-child {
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
