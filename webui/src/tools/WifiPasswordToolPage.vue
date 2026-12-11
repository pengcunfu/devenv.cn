<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { ElMessage } from 'element-plus'
import { rpc } from '@/bridge/rpc'
import type { WifiProfileInfo } from '@/bridge/contracts'

const loading = ref(false)
const profiles = ref<WifiProfileInfo[]>([])
const error = ref('')
const elevated = ref(true)
const hideAll = ref(false)
const masked = ref<Record<number, boolean>>({})
const search = ref('')

const filtered = computed(() => {
  const keyword = search.value.trim().toLowerCase()
  if (!keyword) return profiles.value
  return profiles.value.filter((profile) => profile.name.toLowerCase().includes(keyword))
})

const needsAdmin = computed(() => profiles.value.some((profile) => profile.needsAdmin))

async function scan() {
  loading.value = true
  error.value = ''
  try {
    const result = await rpc.invoke('wifi.scan')
    elevated.value = result.elevated
    if (!result.ok) {
      error.value = result.error || '扫描失败'
      profiles.value = []
      return
    }
    profiles.value = result.profiles
    masked.value = {}
  } catch (exception) {
    error.value = exception instanceof Error ? exception.message : String(exception)
  } finally {
    loading.value = false
  }
}

function displayPassword(profile: WifiProfileInfo) {
  return hideAll.value || masked.value[profile.index] ? '●●●●●●●●' : profile.password
}

function toggleMask(profile: WifiProfileInfo) {
  masked.value = { ...masked.value, [profile.index]: !masked.value[profile.index] }
}

async function copyPassword(profile: WifiProfileInfo) {
  await rpc.invoke('clipboard.setText', { text: profile.password })
  ElMessage.success(`已复制 ${profile.name} 的密码`)
}

function statusText(profile: WifiProfileInfo) {
  if (profile.needsAdmin) return '需要管理员权限'
  if (profile.isOpen) return '开放网络'
  if (profile.isCurrent) return '当前连接'
  return '已保存'
}

async function restartElevated() {
  try {
    const result = await rpc.invoke('app.restartElevated')
    if (!result.ok) ElMessage.warning(result.message || '无法以管理员身份重启')
  } catch (exception) {
    ElMessage.error(exception instanceof Error ? exception.message : String(exception))
  }
}

async function exportList() {  const saved = await rpc.invoke('dialog.saveFile', {
    suggested: 'wifi_scan_result.txt',
    filter: '文本文件|*.txt|所有文件|*.*',
  })
  if (!saved.path) return

  const lines = [`共 ${profiles.value.length} 个 WiFi 配置文件`]
  for (const profile of profiles.value) {
    const suffix = [
      profile.isCurrent ? '当前连接' : '',
      profile.needsAdmin ? '需要管理员权限' : '',
      profile.isOpen ? '开放网络' : '',
    ].filter(Boolean)
    lines.push(
      `${profile.index}\t${profile.name}\t${profile.password}${suffix.length ? '\t' + suffix.join(' / ') : ''}`,
    )
  }

  const result = await rpc.invoke('files.writeText', {
    path: saved.path,
    text: lines.join('\n'),
    encoding: 'UTF-8 (BOM)',
    lineEnding: 'CRLF',
  })
  if (result.ok) ElMessage.success(`已导出 ${profiles.value.length} 个 WiFi 配置`)
  else ElMessage.error(result.message || '导出失败')
}

onMounted(scan)
</script>

<template>
  <section class="wifi-page" data-testid="wifi-password-page">
    <header class="page-head">
      <div>
        <h2>WiFi 密码查看器</h2>
        <p class="hint">读取本机已保存的 WiFi 配置文件与密码，数据只在本机处理。</p>
      </div>
      <div class="head-actions">
        <el-input v-model="search" size="small" placeholder="搜索 WiFi 名称" clearable style="width: 200px" />
        <el-button size="small" :loading="loading" @click="scan">刷新</el-button>
        <el-button size="small" :disabled="profiles.length === 0" @click="exportList">导出</el-button>
        <el-button size="small" @click="hideAll = !hideAll">{{ hideAll ? '显示密码' : '隐藏密码' }}</el-button>
        <el-button v-if="!elevated" size="small" type="warning" @click="restartElevated">
          以管理员身份重启
        </el-button>
      </div>
    </header>

    <el-alert v-if="error" type="error" :title="error" show-icon :closable="false" />
    <el-alert
      v-else-if="!elevated || needsAdmin"
      type="warning"
      show-icon
      :closable="false"
      title="部分 WiFi 密码需要以管理员身份运行才能读取；普通权限下会显示“需要管理员权限”。"
    />

    <el-table v-loading="loading" :data="filtered" height="calc(100vh - 250px)" size="small" border>
      <el-table-column prop="index" label="序号" width="70" align="center" />
      <el-table-column prop="name" label="WiFi 名称" min-width="220">
        <template #default="{ row }">
          <span>{{ row.name }}</span>
          <el-tag v-if="row.isCurrent" size="small" type="success" class="tag">当前连接</el-tag>
        </template>
      </el-table-column>
      <el-table-column label="WiFi 密码" min-width="220">
        <template #default="{ row }">
          <code class="password">{{ displayPassword(row) }}</code>
        </template>
      </el-table-column>
      <el-table-column label="状态" width="140">
        <template #default="{ row }">
          <el-tag size="small" :type="row.needsAdmin ? 'warning' : row.isOpen ? 'info' : 'success'">
            {{ statusText(row) }}
          </el-tag>
        </template>
      </el-table-column>
      <el-table-column label="操作" width="170" fixed="right">
        <template #default="{ row }">
          <el-button size="small" text @click="toggleMask(row)">
            {{ masked[row.index] || hideAll ? '显示' : '隐藏' }}
          </el-button>
          <el-button size="small" text :disabled="row.needsAdmin" @click="copyPassword(row)">复制</el-button>
        </template>
      </el-table-column>
      <template #empty>
        <div class="empty">{{ loading ? '正在扫描…' : '没有读取到已保存的 WiFi 配置' }}</div>
      </template>
    </el-table>
  </section>
</template>

<style scoped>
.wifi-page {
  display: flex;
  flex-direction: column;
  gap: 12px;
  height: 100%;
  min-height: 0;
}

.page-head {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 16px;
}

.page-head h2 {
  margin: 0;
  font-size: 20px;
}

.hint {
  margin: 4px 0 0;
  color: var(--text-muted);
  font-size: 12px;
}

.head-actions {
  display: flex;
  align-items: center;
  gap: 8px;
  flex-wrap: wrap;
}

.tag {
  margin-left: 8px;
}

.password {
  font-family: var(--font-mono);
  font-size: 12px;
  word-break: break-all;
}

.empty {
  padding: 30px;
  color: var(--text-muted);
  text-align: center;
}
</style>
