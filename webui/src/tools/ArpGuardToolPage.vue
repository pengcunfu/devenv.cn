<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, reactive, ref } from 'vue'
import { ElMessage } from 'element-plus'
import ToolPage from '@/components/tools/ToolPage.vue'
import { rpc } from '@/bridge/rpc'
import type { ArpGuardSnapshot } from '@/bridge/contracts'
import { confirmAction } from '@/utils/tools'

const snapshot = ref<ArpGuardSnapshot | null>(null)
const activeTab = ref('devices')
const busy = ref('')
const message = ref('')
const interval = ref(5)
const settings = reactive({
  autoStart: true,
  autoRepair: false,
  notify: true,
})
let timer: number | undefined

const statusType = computed(() => {
  const kind = snapshot.value?.protectionKind
  return kind === 'danger' ? 'danger' : kind === 'warning' ? 'warning' : kind === 'active' ? 'success' : 'info'
})

async function load() {
  try {
    snapshot.value = await rpc.invoke('arp.status')
    settings.autoStart = snapshot.value.autoStart
    settings.autoRepair = snapshot.value.autoRepair
    settings.notify = snapshot.value.notify
    interval.value = snapshot.value.intervalSeconds
  } catch (error) {
    message.value = error instanceof Error ? error.message : String(error)
  }
}

async function run(action: string, label: string) {
  busy.value = action
  try {
    const result = await rpc.invokeAny(action) as { ok: boolean; message: string }
    result.ok ? ElMessage.success(result.message || `${label}完成`) : ElMessage.warning(result.message)
    message.value = result.message
    await load()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  } finally {
    busy.value = ''
  }
}

async function saveSettings() {
  try {
    const result = await rpc.invoke('arp.settings', {
      autoStart: settings.autoStart,
      autoRepair: settings.autoRepair,
      notify: settings.notify,
      intervalSeconds: interval.value,
    })
    result.ok ? ElMessage.success(result.message) : ElMessage.warning(result.message)
    await load()
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function repairAll() {
  if (!await confirmAction('重新写回全部受信任的静态 ARP 绑定？需要管理员权限。', 'ARP 修复'))
    return
  await run('arp.repairAll', '修复')
}

async function bindGateways() {
  if (!await confirmAction('把当前网关绑定为静态 ARP 条目？需要管理员权限。', '绑定网关'))
    return
  await run('arp.bindGateways', '绑定网关')
}

async function scanLan() {
  if (!await confirmAction('扫描局域网 ARP 设备？扫描期间会占用网络。', 'ARP 扫描'))
    return
  await run('arp.scanLan', '扫描')
}

onMounted(() => {
  void load()
  timer = window.setInterval(() => void load(), 2000)
})

onBeforeUnmount(() => {
  if (timer) window.clearInterval(timer)
})
</script>

<template>
  <ToolPage
    title="ARP 防护"
    description="轮询 IPv4 ARP 表，识别网关 MAC 变化、绑定被改写、同一 MAC 多 IP 等欺骗特征；可写回静态绑定。"
    test-id="tool-arp-guard"
  >
    <el-card shadow="never" class="tool-card">
      <div class="status-row">
        <el-tag :type="statusType" effect="dark">{{ snapshot?.protectionText ?? '读取中…' }}</el-tag>
        <span class="field-hint">{{ snapshot?.summary }}</span>
        <span class="field-hint">{{ snapshot?.isElevated ? '管理员权限' : '普通权限' }}</span>
      </div>
      <div class="gateway">{{ snapshot?.gatewaySummary }}</div>
      <div class="actions">
        <el-button
          :type="snapshot?.monitoring ? 'warning' : 'success'"
          :loading="busy === (snapshot?.monitoring ? 'arp.stop' : 'arp.start')"
          @click="run(snapshot?.monitoring ? 'arp.stop' : 'arp.start', snapshot?.monitoring ? '停止' : '开启')"
        >
          {{ snapshot?.monitoring ? '停止监控' : '开启监控' }}
        </el-button>
        <el-button :loading="busy === 'arp.refresh'" @click="run('arp.refresh', '刷新')">刷新</el-button>
        <el-button :loading="busy === 'arp.bindGateways'" @click="bindGateways">绑定网关</el-button>
        <el-button :loading="busy === 'arp.learnBaselines'" @click="run('arp.learnBaselines', '学习基线')">学习网关基线</el-button>
        <el-button type="danger" :loading="busy === 'arp.repairAll'" @click="repairAll">修复全部绑定</el-button>
        <el-button :loading="busy === 'arp.scanLan'" @click="scanLan">扫描局域网</el-button>
        <el-button :loading="busy === 'arp.clearEvents'" @click="run('arp.clearEvents', '清空事件')">清空事件</el-button>
      </div>
      <el-progress
        v-if="snapshot?.scanning"
        :percentage="snapshot.scanTotal > 0 ? Math.round(snapshot.scanDone * 100 / snapshot.scanTotal) : 0"
        :stroke-width="6"
        class="scan-progress"
      />
      <div v-if="message" class="field-hint">{{ message }}</div>
    </el-card>

    <div class="summary-grid">
      <div class="summary-card"><span>高危</span><strong class="text-danger">{{ snapshot?.dangerCount ?? 0 }}</strong></div>
      <div class="summary-card"><span>警告</span><strong class="text-warning">{{ snapshot?.warningCount ?? 0 }}</strong></div>
      <div class="summary-card"><span>受信任绑定</span><strong>{{ snapshot?.trustedCount ?? 0 }}</strong></div>
      <div class="summary-card"><span>在线设备</span><strong>{{ snapshot?.presentCount ?? 0 }}</strong></div>
    </div>

    <el-card shadow="never" class="tool-card">
      <div class="settings-row">
        <el-checkbox v-model="settings.autoStart">启动时自动开启监控</el-checkbox>
        <el-checkbox v-model="settings.autoRepair">发现威胁时自动修复</el-checkbox>
        <el-checkbox v-model="settings.notify">威胁时显示托盘通知</el-checkbox>
        <span class="field-hint">检测间隔</span>
        <el-input-number v-model="interval" :min="2" :max="60" controls-position="right" />
        <span class="field-hint">秒</span>
        <el-button @click="saveSettings">保存设置</el-button>
      </div>
    </el-card>

    <el-tabs v-model="activeTab">
      <el-tab-pane label="ARP 设备" name="devices">
        <el-card shadow="never" class="tool-card">
          <el-table :data="snapshot?.devices ?? []" size="small" height="420">
            <el-table-column prop="interfaceName" label="网卡" width="150" show-overflow-tooltip />
            <el-table-column prop="ipAddress" label="IP" width="140" />
            <el-table-column prop="macAddress" label="MAC" width="170" />
            <el-table-column label="状态" width="110">
              <template #default="{ row }">
                <el-tag size="small" effect="plain" :type="row.statusKind === 'trusted' ? 'success' : row.statusKind === 'danger' ? 'danger' : row.statusKind === 'warning' ? 'warning' : 'info'">
                  {{ row.statusText }}
                </el-tag>
              </template>
            </el-table-column>
            <el-table-column prop="note" label="说明" min-width="240" show-overflow-tooltip />
            <el-table-column label="属性" width="150">
              <template #default="{ row }">
                <el-tag v-if="row.isGateway" size="small" type="warning" effect="plain">网关</el-tag>
                <el-tag v-if="row.isStatic" size="small" type="success" effect="plain">静态</el-tag>
              </template>
            </el-table-column>
          </el-table>
        </el-card>
      </el-tab-pane>

      <el-tab-pane label="绑定" name="bindings">
        <el-card shadow="never" class="tool-card">
          <el-table :data="snapshot?.bindings ?? []" size="small" height="420">
            <el-table-column prop="interfaceName" label="网卡" width="160" show-overflow-tooltip />
            <el-table-column prop="ipAddress" label="IP" width="160" />
            <el-table-column prop="macAddress" label="MAC" width="180" />
            <el-table-column prop="boundAt" label="绑定时间" min-width="180" />
            <el-table-column label="网关" width="90">
              <template #default="{ row }">
                <el-tag v-if="row.isGateway" size="small" type="warning" effect="plain">是</el-tag>
              </template>
            </el-table-column>
          </el-table>
        </el-card>
      </el-tab-pane>

      <el-tab-pane label="事件" name="events">
        <el-card shadow="never" class="tool-card">
          <el-table :data="snapshot?.events ?? []" size="small" height="420">
            <el-table-column prop="timeText" label="时间" width="130" />
            <el-table-column label="级别" width="80">
              <template #default="{ row }">
                <el-tag size="small" effect="plain" :type="row.levelKind === 'danger' ? 'danger' : row.levelKind === 'warning' ? 'warning' : 'info'">
                  {{ row.levelText }}
                </el-tag>
              </template>
            </el-table-column>
            <el-table-column prop="kind" label="类型" width="150" show-overflow-tooltip />
            <el-table-column prop="interfaceName" label="网卡" width="130" show-overflow-tooltip />
            <el-table-column prop="ipAddress" label="IP" width="130" />
            <el-table-column prop="macChangeText" label="MAC 变化" width="250" show-overflow-tooltip />
            <el-table-column prop="message" label="说明" min-width="260" show-overflow-tooltip />
            <el-table-column prop="resolution" label="处置" min-width="180" show-overflow-tooltip />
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

.status-row,
.actions,
.settings-row {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 10px;
}

.actions {
  margin-top: 12px;
}

.settings-row {
  gap: 12px;
}

.gateway {
  margin-top: 10px;
  color: var(--text-secondary);
  font-size: 12px;
}

.field-hint {
  color: var(--text-muted);
  font-size: 12px;
}

.scan-progress {
  margin-top: 10px;
  max-width: 620px;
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
  font-size: 18px;
  font-weight: 650;
}

.text-danger { color: var(--danger); }
.text-warning { color: var(--warning); }

@media (max-width: 1000px) {
  .summary-grid {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }
}
</style>
