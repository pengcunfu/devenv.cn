<script setup lang="ts">
import { ref } from 'vue'
import { useRouter } from 'vue-router'
import { ElMessage } from 'element-plus'
import { rpc } from '@/bridge/rpc'
import { useAppStore } from '@/stores/app'

const router = useRouter()
const app = useAppStore()
const checking = ref(false)
const updateMessage = ref('')
const updateDetail = ref('')

async function checkUpdate() {
  checking.value = true
  try {
    const result = await rpc.invoke('update.check')
    updateMessage.value = result.message
    updateDetail.value = result.pendingVersion
      ? `当前 v${result.currentVersion ?? app.version}，新版本 v${result.pendingVersion}`
      : `当前 v${result.currentVersion ?? app.version}`
    if (!result.ok)
      ElMessage.warning(result.message)
  } catch (error) {
    const message = error instanceof Error ? error.message : String(error)
    updateMessage.value = `检查更新失败：${message}`
    updateDetail.value = ''
    ElMessage.error(updateMessage.value)
  } finally {
    checking.value = false
  }
}

async function openUrl(url: string) {
  try {
    const result = await rpc.invoke('shell.openUrl', { url })
    if (!result.ok) ElMessage.warning(result.message)
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function openLogs() {
  try {
    const result = await rpc.invoke('shell.openLogs')
    if (!result.ok) ElMessage.warning(result.message)
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}
</script>

<template>
  <section class="about-page" data-testid="about-page">
    <header class="page-header">
      <div>
        <h1>关于与帮助</h1>
        <p>燧岚开发盒子</p>
      </div>
      <el-button @click="router.push('/')">返回首页</el-button>
    </header>

    <el-card shadow="never" class="about-card">
      <div class="brand">燧岚开发盒子</div>
      <p class="version">v{{ app.version }}</p>
      <p class="description">
        把开发环境、熔岩环境、常用 Windows 系统工具与实用小工具收进同一个窗口，
        并提供文件快速预览、截图 OCR、取色、语音输入与网页翻译。
      </p>
      <el-descriptions :column="2" border>
        <el-descriptions-item label="运行时">{{ app.info?.runtime ?? '未知' }}</el-descriptions-item>
        <el-descriptions-item label="当前主题">{{ app.theme === 'dark' ? '深色' : '浅色' }}</el-descriptions-item>
        <el-descriptions-item label="官网" :span="2">devenv.cn</el-descriptions-item>
      </el-descriptions>
    </el-card>

    <el-card shadow="never" class="about-card">
      <template #header><span>更新与诊断</span></template>
      <div class="about-actions">
        <el-button type="primary" :loading="checking" data-testid="check-update" @click="checkUpdate">
          检查更新
        </el-button>
        <el-button @click="openUrl('https://devenv.cn/')">打开官网</el-button>
        <el-button @click="openUrl('https://devenv.cn/guide/')">在线文档</el-button>
        <el-button @click="openLogs">打开日志目录</el-button>
      </div>
      <el-alert
        v-if="updateMessage"
        class="update-result"
        :type="updateMessage.includes('新版本') ? 'success' : 'info'"
        :title="updateMessage"
        :description="updateDetail"
        show-icon
        :closable="false"
      />
    </el-card>
  </section>
</template>

<style scoped>
.about-page {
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

.about-card {
  border-radius: var(--radius);
}

.brand {
  font-size: 26px;
  font-weight: 700;
}

.version {
  margin: 4px 0 16px;
  color: var(--accent);
  font-weight: 600;
}

.description {
  max-width: 680px;
  color: var(--text-secondary);
  line-height: 1.75;
}

.about-actions {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}

.update-result {
  margin-top: 14px;
}
</style>
