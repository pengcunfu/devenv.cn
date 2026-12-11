import { defineStore } from 'pinia'
import { ElMessage } from 'element-plus'
import { rpc } from '@/bridge/rpc'
import type { AppConfig, OperationResult } from '@/bridge/contracts'
import { useAppStore } from './app'

export const useSettingsStore = defineStore('settings', {
  state: () => ({
    config: null as AppConfig | null,
    loading: false,
    saving: false,
    error: '',
  }),

  getters: {
    darkMode: (state) => state.config?.darkMode ?? false,
  },

  actions: {
    async load() {
      this.loading = true
      try {
        this.config = await rpc.invoke('settings.get')
        this.error = ''
      } catch (error) {
        this.error = `加载设置失败：${error instanceof Error ? error.message : String(error)}`
      } finally {
        this.loading = false
      }
    },

    async setDarkMode(dark: boolean) {
      if (!this.config) return
      this.config.darkMode = dark
      try {
        await useAppStore().setTheme(dark)
      } catch (error) {
        ElMessage.error(`主题切换失败：${error instanceof Error ? error.message : String(error)}`)
      }
    },

    async save(silent = false): Promise<OperationResult | null> {
      if (!this.config) return null
      this.saving = true
      try {
        const result = await rpc.invoke('settings.saveGeneral', this.config)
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

    async saveHotkeys(silent = false): Promise<OperationResult | null> {
      if (!this.config) return null
      try {
        const result = await rpc.invoke('settings.saveHotkeys', {
          showWindowHotkey: this.config.showWindowHotkey,
          clipboardHotkey: this.config.clipboardHotkey,
          translatorHotkey: this.config.translatorHotkey,
        })
        if (!silent) {
          if (result.ok) ElMessage.success(result.message || '快捷键已保存')
          else ElMessage.warning(result.message || '快捷键保存失败')
        }
        return result
      } catch (error) {
        const message = `保存快捷键失败：${error instanceof Error ? error.message : String(error)}`
        if (!silent) ElMessage.error(message)
        return { ok: false, message }
      }
    },
  },
})
