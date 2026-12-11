<script setup lang="ts">
import { computed } from 'vue'
import { useRoute, useRouter } from 'vue-router'

const route = useRoute()
const router = useRouter()

const title = computed(() => (route.path === '/lava' ? '熔岩环境' : '开发环境'))
const features = computed(() =>
  route.path === '/lava'
    ? ['进程与目录', '软件目录', '下载与历史', '镜像配置', '环境扫描', '数据目录']
    : ['服务列表', '启动 / 停止', '实时日志', '服务配置', '目录跳转'],
)
</script>

<template>
  <section class="workspace-page" data-testid="workspace-page">
    <header class="page-header">
      <div>
        <h1>{{ title }}</h1>
        <p>该工作区将在 P2–P3 迁移为 Vue 页面，当前先验证路由与外壳。</p>
      </div>
      <el-button @click="router.push('/')">返回首页</el-button>
    </header>

    <el-card shadow="never" class="workspace-card">
      <div class="workspace-badge">P2–P3</div>
      <h2>{{ title }}内容区</h2>
      <p>迁移时会把现有表格、页签与操作接到 Bridge 方法，旧 WPF 视图在功能对齐后删除。</p>
      <div class="feature-chips">
        <el-tag v-for="feature in features" :key="feature" effect="plain">{{ feature }}</el-tag>
      </div>
    </el-card>
  </section>
</template>

<style scoped>
.workspace-page {
  display: flex;
  flex-direction: column;
  gap: 16px;
  max-width: 980px;
  margin: 0 auto;
}

.page-header {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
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

.workspace-card {
  border-radius: var(--radius);
}

.workspace-badge {
  display: inline-flex;
  padding: 2px 8px;
  border-radius: 999px;
  background: var(--accent-soft);
  color: var(--accent);
  font-size: 11px;
  font-weight: 600;
  letter-spacing: 0.04em;
}

.workspace-card h2 {
  margin: 12px 0 6px;
  font-size: 18px;
}

.workspace-card p {
  color: var(--text-secondary);
  line-height: 1.7;
}

.feature-chips {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
  margin-top: 14px;
}
</style>
