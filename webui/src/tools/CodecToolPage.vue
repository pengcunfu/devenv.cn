<script setup lang="ts">
import { computed, ref } from 'vue'
import { ElMessage } from 'element-plus'
import ToolPage from '@/components/tools/ToolPage.vue'
import { rpc } from '@/bridge/rpc'
import { copyText } from '@/utils/tools'

const kinds = [
  { value: 'base64', label: 'Base64' },
  { value: 'url', label: 'URL 编码' },
  { value: 'hex', label: 'Hex' },
  { value: 'unicode', label: 'Unicode' },
  { value: 'html', label: 'HTML 实体' },
  { value: 'aes', label: 'AES-256-CBC' },
  { value: 'xor', label: 'XOR' },
  { value: 'hash', label: '哈希' },
  { value: 'time', label: 'Unix 时间' },
]

const encodings = ['UTF-8', 'UTF-16LE', 'UTF-16BE', 'GBK', 'ASCII']
const hashAlgorithms = ['MD5', 'SHA1', 'SHA256', 'SHA384', 'SHA512']

const kind = ref('base64')
const input = ref('')
const output = ref('')
const encoding = ref('UTF-8')
const password = ref('')
const algorithm = ref('SHA256')
const useMilliseconds = ref(false)
const message = ref('')
const busy = ref(false)

const showsEncoding = computed(() => ['base64', 'hex', 'aes', 'xor', 'hash'].includes(kind.value))
const showsPassword = computed(() => ['aes', 'xor'].includes(kind.value))
const showsHash = computed(() => kind.value === 'hash')
const showsTime = computed(() => kind.value === 'time')
const showsPair = computed(() => !showsHash.value && !showsTime.value)

async function run(operation: string) {
  if (busy.value) return
  busy.value = true
  try {
    const result = await rpc.invoke('codec.convert', {
      kind: kind.value,
      operation,
      input: input.value,
      encoding: encoding.value,
      password: password.value,
      algorithm: algorithm.value,
      useMilliseconds: useMilliseconds.value,
    })
    if (result.ok) {
      output.value = result.text
      message.value = '完成'
    } else {
      message.value = result.error
      ElMessage.warning(result.error)
    }
  } catch (error) {
    message.value = error instanceof Error ? error.message : String(error)
    ElMessage.error(message.value)
  } finally {
    busy.value = false
  }
}

function swap() {
  ;[input.value, output.value] = [output.value, input.value]
}
</script>

<template>
  <ToolPage
    title="编码工具箱"
    description="Base64 / URL / Hex / Unicode / HTML 编解码，AES-256-CBC 与 XOR 加解密，文本哈希与 Unix 时间转换。"
    test-id="tool-codec"
  >
    <el-card shadow="never" class="tool-card">
      <div class="kind-row">
        <el-radio-group v-model="kind">
          <el-radio-button v-for="item in kinds" :key="item.value" :value="item.value">
            {{ item.label }}
          </el-radio-button>
        </el-radio-group>
      </div>

      <div v-if="showsEncoding || showsPassword || showsHash || showsTime" class="options">
        <el-select v-if="showsEncoding" v-model="encoding" style="width: 150px">
          <el-option v-for="item in encodings" :key="item" :value="item" :label="item" />
        </el-select>
        <el-select v-if="showsHash" v-model="algorithm" style="width: 150px">
          <el-option v-for="item in hashAlgorithms" :key="item" :value="item" :label="item" />
        </el-select>
        <el-input
          v-if="showsPassword"
          v-model="password"
          type="password"
          show-password
          placeholder="密钥 / 密码"
          style="width: 220px"
        />
        <el-checkbox v-if="showsTime" v-model="useMilliseconds">毫秒时间戳</el-checkbox>
      </div>

      <div class="codec-grid">
        <div>
          <div class="field-label">输入</div>
          <el-input v-model="input" type="textarea" :autosize="{ minRows: 12, maxRows: 24 }" class="code-area" spellcheck="false" />
        </div>
        <div>
          <div class="field-label">输出</div>
          <el-input v-model="output" type="textarea" :autosize="{ minRows: 12, maxRows: 24 }" class="code-area" readonly spellcheck="false" />
        </div>
      </div>

      <div class="actions">
        <template v-if="showsPair">
          <el-button type="primary" :loading="busy" @click="run('encode')">{{ ['aes', 'xor'].includes(kind) ? '加密' : '编码' }}</el-button>
          <el-button :loading="busy" @click="run('decode')">{{ ['aes', 'xor'].includes(kind) ? '解密' : '解码' }}</el-button>
        </template>
        <el-button v-if="showsHash" type="primary" :loading="busy" @click="run('hash')">计算哈希</el-button>
        <template v-if="showsTime">
          <el-button type="primary" :loading="busy" @click="run('toDate')">时间戳 → 时间</el-button>
          <el-button :loading="busy" @click="run('toUnix')">时间 → 时间戳</el-button>
          <el-button :loading="busy" @click="run('now')">当前时间</el-button>
        </template>
        <el-button @click="swap">交换</el-button>
        <el-button @click="copyText(output)">复制输出</el-button>
        <el-button @click="input = ''; output = ''; message = ''">清空</el-button>
        <span v-if="message" class="status">{{ message }}</span>
      </div>
    </el-card>
  </ToolPage>
</template>

<style scoped>
.tool-card {
  border-radius: var(--radius);
}

.kind-row {
  margin-bottom: 12px;
  overflow-x: auto;
}

.options {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 10px;
  margin-bottom: 12px;
}

.codec-grid {
  display: grid;
  grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
  gap: 12px;
}

.field-label {
  margin-bottom: 6px;
  color: var(--text-secondary);
  font-size: 12px;
}

.code-area :deep(textarea) {
  font-family: var(--font-mono);
  font-size: 12px;
  line-height: 1.6;
}

.actions {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
  margin-top: 12px;
}

.status {
  margin-left: 8px;
  color: var(--text-muted);
  font-size: 12px;
}

@media (max-width: 900px) {
  .codec-grid {
    grid-template-columns: 1fr;
  }
}
</style>
