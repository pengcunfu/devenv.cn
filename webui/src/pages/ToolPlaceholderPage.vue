<script setup lang="ts">
import { ElMessage } from 'element-plus'
import { useRouter } from 'vue-router'
import { rpc } from '@/bridge/rpc'

const props = defineProps<{ id: string }>()
const router = useRouter()

async function openLegacy() {
  try {
    const result = await rpc.invoke('tool.open', { id: props.id })
    result.ok ? ElMessage.success(result.message || '已打开旧工具窗') : ElMessage.warning(result.message)
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}
</script>

<template>
  <section class="tool-page" data-testid="tool-placeholder">
    <header class="page-header">
      <div>
        <h1>工具：{{ id }}</h1>
        <p>这个工具 id 还没有注册到 Vue 路由；内置工具已全部迁移，出现此页通常表示 id 拼写错误。</p>
      </div>
      <div class="page-actions">
        <el-button @click="router.push('/')">返回首页</el-button>
        <el-button type="primary" @click="openLegacy">在旧窗口中打开</el-button>
      </div>
    </header>

    <el-card shadow="never" class="tool-card">
      <code>tool.open {{ id }}</code>
      <p>
        迁移顺序：纯表单工具、文件工具与右键菜单已完成；接下来是监控与熔岩，最后是 SigXor 预览。
      </p>
    </el-card>
  </section>
</template>

<style scoped>
.tool-page {
  display: flex;
  flex-direction: column;
  gap: 16px;
  max-width: 860px;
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

.page-actions {
  display: flex;
  gap: 8px;
}

.tool-card {
  border-radius: var(--radius);
  color: var(--text-secondary);
  line-height: 1.7;
}

.tool-card code {
  color: var(--accent);
  font-family: 'Cascadia Code', Consolas, monospace;
}
</style>
