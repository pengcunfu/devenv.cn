import { defineStore } from 'pinia'
import { ElMessage } from 'element-plus'
import { rpc } from '@/bridge/rpc'
import type { OperationResult, SigXorServiceStatus, SigXorSettings } from '@/bridge/contracts'

export const useSigXorSettingsStore = defineStore('sigxorSettings', {
  state: () => ({
    settings: null as SigXorSettings | null,
    status: null as SigXorServiceStatus | null,
    loading: false,
    saving: false,
    statusLoading: false,
    error: '',
  }),

  actions: {
    async load() {
      this.loading = true
      try {
        this.settings = await rpc.invoke('sigxor.settings.get')
        this.error = ''
      } catch (error) {
        this.error = `加载 SigXor 设置失败：${error instanceof Error ? error.message : String(error)}`
      } finally {
        this.loading = false
      }
    },

    async save(silent = false): Promise<OperationResult | null> {
      if (!this.settings) return null
      this.saving = true
      try {
        const result = await rpc.invoke('sigxor.settings.save', this.settings)
        if (!silent) {
          if (result.ok) ElMessage.success(result.message || '已保存')
          else ElMessage.warning(result.message || '保存失败')
        }
        return result
      } catch (error) {
        const message = `保存失败：${error instanceof Error ? error.message : String(error)}`
        if (!silent) ElMessage.error(message)
        return { ok: false, message }
      } finally {
        this.saving = false
      }
    },

    async loadStatus() {
      this.statusLoading = true
      try {
        this.status = await rpc.invoke('sigxor.service.status')
      } catch (error) {
        ElMessage.error(`读取服务状态失败：${error instanceof Error ? error.message : String(error)}`)
      } finally {
        this.statusLoading = false
      }
    },
  },
})
