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
        <p>{{ route.path === '/lava' ? '管理绿色版本地进程、软件目录与下载镜像。' : '配置、启动与停止本地开发服务。' }}</p>
      </div>
      <el-button @click="router.push('/')">返回首页</el-button>
    </header>

    <el-card shadow="never" class="workspace-card">
      <h2>{{ title }}内容区</h2>
      <p>{{ route.path === '/lava' ? '在这里查看进程与软件目录、下载与历史、镜像配置与环境扫描结果。' : '在这里管理服务列表、启动与停止、实时日志、服务配置与目录跳转。' }}</p>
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
