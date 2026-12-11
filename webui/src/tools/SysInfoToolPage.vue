<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { ElMessage } from 'element-plus'
import ToolPage from '@/components/tools/ToolPage.vue'
import { rpc } from '@/bridge/rpc'
import type { SysInfoGroup } from '@/bridge/contracts'
import { copyText } from '@/utils/tools'

const groups = ref<SysInfoGroup[]>([])
const loading = ref(false)
const status = ref('正在读取系统信息…')

async function load() {
  loading.value = true
  status.value = '正在读取系统信息…'
  try {
    groups.value = await rpc.invoke('sysinfo.get')
    status.value = `已读取 ${groups.value.length} 组信息 · ${new Date().toLocaleTimeString()}`
  } catch (error) {
    status.value = '读取失败'
    ElMessage.error(error instanceof Error ? error.message : String(error))
  } finally {
    loading.value = false
  }
}

async function copyAll() {
  const lines: string[] = []
  for (const group of groups.value) {
    lines.push(`[${group.title}]`)
    for (const item of group.items)
      lines.push(`${item.name}\t${item.value}`)
    lines.push('')
  }
  await copyText(lines.join('\n'))
}

onMounted(load)
</script>

<template>
  <ToolPage
    title="系统信息"
    description="只读采集操作系统、计算机、处理器、内存、磁盘、显卡与网络适配器信息。"
    test-id="tool-sysinfo"
  >
    <el-card shadow="never" class="tool-card">
      <div class="actions">
        <el-button type="primary" :loading="loading" data-testid="sysinfo-refresh" @click="load">刷新</el-button>
        <el-button :disabled="groups.length === 0" @click="copyAll">复制全部</el-button>
        <span class="status">{{ status }}</span>
      </div>
    </el-card>

    <el-card v-for="group in groups" :key="group.title" shadow="never" class="tool-card">
      <template #header><span>{{ group.title }}</span></template>
      <el-descriptions :column="2" border size="small">
        <el-descriptions-item
          v-for="item in group.items"
          :key="item.name"
          :label="item.name"
        >
          {{ item.value }}
        </el-descriptions-item>
      </el-descriptions>
    </el-card>
  </ToolPage>
</template>

<style scoped>
.tool-card {
  border-radius: var(--radius);
}

.actions {
  display: flex;
  align-items: center;
  gap: 8px;
}

.status {
  color: var(--text-muted);
  font-size: 12px;
}
</style>
