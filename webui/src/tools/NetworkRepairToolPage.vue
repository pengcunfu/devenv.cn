<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { ElMessage } from 'element-plus'
import ToolPage from '@/components/tools/ToolPage.vue'
import { rpc } from '@/bridge/rpc'
import type {
  AdapterView,
  ConnectivityResult,
  DiagnosticReport,
  DnsServerView,
  HostsStateView,
  ProxyStateView,
  RepairHistoryEntry,
  RepairOutcome,
} from '@/bridge/contracts'
import { confirmAction } from '@/utils/tools'

const activeTab = ref('diagnose')
const report = ref<DiagnosticReport | null>(null)
const adapters = ref<AdapterView[]>([])
const dns = ref<DnsServerView[]>([])
const proxy = ref<ProxyStateView | null>(null)
const hosts = ref<HostsStateView | null>(null)
const history = ref<RepairHistoryEntry[]>([])
const progressText = ref('')
const busy = ref('')
const outcome = ref<RepairOutcome | null>(null)
const connectivityTarget = ref('www.baidu.com')
const connectivity = ref<ConnectivityResult | null>(null)
const unsubscribers: Array<() => void> = []

const statusType = (status: number) => status === 3 ? 'danger' : status === 2 ? 'warning' : status === 0 ? 'success' : 'info'
const statusText = (status: number) => status === 3 ? '异常' : status === 2 ? '警告' : status === 0 ? '正常' : status === 1 ? '提示' : '未知'
const healthType = computed(() => {
  const score = report.value?.healthScore ?? 100
  return score >= 90 ? 'success' : score >= 60 ? 'warning' : 'danger'
})

async function loadBasics() {
  try {
    const [adapterList, dnsList, proxyState, hostsState, historyList] = await Promise.all([
      rpc.invoke('netrepair.adapters'),
      rpc.invoke('netrepair.dns'),
      rpc.invoke('netrepair.proxy'),
      rpc.invoke('netrepair.hosts'),
      rpc.invoke('netrepair.history'),
    ])
    adapters.value = adapterList
    dns.value = dnsList
    proxy.value = proxyState
    hosts.value = hostsState
    history.value = historyList
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function diagnose() {
  busy.value = 'diagnose'
  progressText.value = '准备诊断…'
  try {
    const result = await rpc.invoke('netrepair.diagnose')
    if (!result.ok) {
      busy.value = ''
      ElMessage.warning(result.message)
    }
  } catch (error) {
    busy.value = ''
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

function onDiagnoseDone(value: DiagnosticReport) {
  busy.value = ''
  progressText.value = ''
  if (value.error) {
    ElMessage.error(value.error)
    return
  }
  report.value = value
  void loadBasics()
}

async function applyFix(fixId: string, adapterName?: string, primaryDns?: string, secondaryDns?: string) {
  if (!fixId) return
  if (!await confirmAction(`执行修复「${fixId}」？部分操作可能需要管理员权限或重启资源管理器。`, '断网修复'))
    return
  busy.value = fixId
  outcome.value = null
  try {
    const result = await rpc.invoke('netrepair.applyFix', {
      fixId,
      adapterName,
      primaryDns,
      secondaryDns,
    })
    if (!result.ok) {
      busy.value = ''
      ElMessage.warning(result.message)
    }
  } catch (error) {
    busy.value = ''
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function fullRepair() {
  if (!await confirmAction('执行一键修复？会恢复 DHCP、关闭代理、清理 Hosts、重置网络协议并刷新 DNS，可能需要管理员权限。', '一键修复'))
    return
  busy.value = 'full-repair'
  outcome.value = null
  try {
    const result = await rpc.invoke('netrepair.fullRepair')
    if (!result.ok) {
      busy.value = ''
      ElMessage.warning(result.message)
    }
  } catch (error) {
    busy.value = ''
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

function onFixDone(value: RepairOutcome) {
  busy.value = ''
  outcome.value = value
  value.succeeded ? ElMessage.success(value.summary || value.title) : ElMessage.warning(value.summary || '修复失败')
  void diagnose()
}

async function testConnectivity() {
  busy.value = 'connectivity'
  try {
    connectivity.value = await rpc.invoke('netrepair.connectivity', { target: connectivityTarget.value })
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  } finally {
    busy.value = ''
  }
}

async function clearHistory() {
  if (!await confirmAction('清除修复历史？备份文件不会被删除。', '断网修复'))
    return
  try {
    await rpc.invoke('netrepair.clearHistory')
    await loadBasics()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

onMounted(() => {
  void loadBasics()
  unsubscribers.push(
    rpc.on('netrepair.progress', (payload) => { progressText.value = payload.message }),
    rpc.on('netrepair.diagnose.done', onDiagnoseDone),
    rpc.on('netrepair.fix.done', onFixDone),
  )
})

onBeforeUnmount(() => {
  for (const unsubscribe of unsubscribers)
    unsubscribe()
})
</script>

<template>
  <ToolPage
    title="断网修复"
    description="诊断适配器、网关、DNS、代理、Hosts 与协议状态；按需执行修复，部分操作需要管理员权限。"
    test-id="tool-net-repair"
  >
    <el-card shadow="never" class="tool-card">
      <div class="toolbar">
        <el-button type="primary" :loading="busy === 'diagnose'" @click="diagnose">一键诊断</el-button>
        <el-button type="danger" :loading="busy === 'full-repair'" @click="fullRepair">一键修复</el-button>
        <el-button :loading="busy === 'connectivity'" @click="testConnectivity">连通性测试</el-button>
        <el-input v-model="connectivityTarget" style="width: 220px" placeholder="域名或 IP" />
        <span class="field-hint">{{ progressText }}</span>
      </div>
      <div v-if="connectivity" class="field-hint">
        连通性：{{ connectivity.target }} · {{ connectivity.summary }}
      </div>
    </el-card>

    <template v-if="report">
      <div class="summary-grid">
        <div class="summary-card"><span>健康度</span><strong :class="`text-${healthType}`">{{ report.healthScore }}</strong></div>
        <div class="summary-card"><span>结论</span><strong>{{ report.overviewText }}</strong></div>
        <div class="summary-card"><span>异常 / 警告</span><strong>{{ report.errorCount }} / {{ report.warningCount }}</strong></div>
        <div class="summary-card"><span>权限</span><strong>{{ report.requiresAdministrator ? '需要管理员' : '普通权限' }}</strong></div>
      </div>
    </template>

    <el-alert
      v-if="outcome"
      :type="outcome.succeeded ? 'success' : 'warning'"
      :title="`${outcome.title}：${outcome.summary}`"
      :description="outcome.requiresRestart ? '需要重启电脑后生效。' : ''"
      show-icon
      :closable="false"
    />

    <el-tabs v-model="activeTab">
      <el-tab-pane label="诊断" name="diagnose">
        <el-card shadow="never" class="tool-card">
          <el-table :data="report?.checks ?? []" size="small" height="360">
            <el-table-column prop="title" label="检查项" width="160" />
            <el-table-column label="状态" width="90">
              <template #default="{ row }">
                <el-tag size="small" effect="plain" :type="statusType(row.status)">{{ statusText(row.status) }}</el-tag>
              </template>
            </el-table-column>
            <el-table-column prop="summary" label="结论" min-width="260" show-overflow-tooltip />
            <el-table-column prop="detail" label="详情" min-width="220" show-overflow-tooltip />
            <el-table-column label="修复" width="120" fixed="right">
              <template #default="{ row }">
                <el-button v-if="row.fixId" size="small" type="primary" :loading="busy === row.fixId" @click="applyFix(row.fixId)">
                  {{ row.fixText || '修复' }}
                </el-button>
              </template>
            </el-table-column>
          </el-table>
        </el-card>
        <div class="summary-grid">
          <div class="summary-card"><span>DNS</span><strong>{{ dns.map(d => `${d.adapterName}: ${d.serversText}`).join('；') || '—' }}</strong></div>
          <div class="summary-card"><span>系统代理</span><strong>{{ proxy?.enabled ? proxy.server : '未启用' }}</strong></div>
          <div class="summary-card"><span>Hosts</span><strong>{{ hosts?.summary ?? '—' }}</strong></div>
        </div>
      </el-tab-pane>

      <el-tab-pane label="适配器" name="adapters">
        <el-card shadow="never" class="tool-card">
          <el-table :data="adapters" size="small" height="420">
            <el-table-column prop="name" label="名称" width="160" show-overflow-tooltip />
            <el-table-column prop="description" label="描述" min-width="200" show-overflow-tooltip />
            <el-table-column prop="statusText" label="状态" width="100" />
            <el-table-column prop="ipv4Text" label="IPv4" width="150" />
            <el-table-column prop="gatewayText" label="网关" width="140" />
            <el-table-column prop="dnsText" label="DNS" width="180" show-overflow-tooltip />
            <el-table-column label="操作" width="330" fixed="right">
              <template #default="{ row }">
                <el-button size="small" text @click="applyFix('enable-adapter', row.name)">启用</el-button>
                <el-button size="small" text @click="applyFix('disable-adapter', row.name)">禁用</el-button>
                <el-button size="small" text @click="applyFix('restart-adapter', row.name)">重启</el-button>
                <el-button size="small" text @click="applyFix('set-public-dns', row.name, '1.1.1.1', '8.8.8.8')">公共 DNS</el-button>
                <el-button size="small" text @click="applyFix('restore-auto-dns', row.name)">自动 DNS</el-button>
              </template>
            </el-table-column>
          </el-table>
        </el-card>
      </el-tab-pane>

      <el-tab-pane label="历史" name="history">
        <el-card shadow="never" class="tool-card">
          <div class="toolbar">
            <el-button @click="loadBasics">刷新</el-button>
            <el-button @click="clearHistory">清除历史</el-button>
          </div>
          <el-table :data="history" size="small" height="420">
            <el-table-column prop="timeText" label="时间" width="180" />
            <el-table-column prop="title" label="操作" width="160" />
            <el-table-column label="结果" width="90">
              <template #default="{ row }">
                <el-tag size="small" effect="plain" :type="row.succeeded ? 'success' : 'danger'">{{ row.succeeded ? '成功' : '失败' }}</el-tag>
              </template>
            </el-table-column>
            <el-table-column prop="summary" label="摘要" min-width="280" show-overflow-tooltip />
            <el-table-column prop="backupPath" label="备份" min-width="220" show-overflow-tooltip />
          </el-table>
        </el-card>
      </el-tab-pane>
    </el-tabs>
  </ToolPage>
</template>

<style scoped>
.tool-card {
  border-radius: var(--radius);
  margin-bottom: 12px;
}

.toolbar {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
}

.field-hint {
  color: var(--text-muted);
  font-size: 12px;
}

.summary-grid {
  display: grid;
  grid-template-columns: repeat(4, minmax(0, 1fr));
  gap: 10px;
  margin-bottom: 12px;
}

.summary-card {
  display: flex;
  flex-direction: column;
  gap: 4px;
  padding: 12px 14px;
  border: 1px solid var(--border);
  border-radius: var(--radius-sm);
  background: var(--surface-alt);
}

.summary-card span {
  color: var(--text-muted);
  font-size: 12px;
}

.summary-card strong {
  font-size: 15px;
  overflow-wrap: anywhere;
}

.text-success { color: var(--success); }
.text-warning { color: var(--warning); }
.text-danger { color: var(--danger); }

@media (max-width: 1000px) {
  .summary-grid {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }
}
</style>
