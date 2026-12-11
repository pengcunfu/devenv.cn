import { defineStore } from 'pinia'
import { rpc } from '@/bridge/rpc'
import type { AppInfo, ThemeName } from '@/bridge/contracts'

export const useAppStore = defineStore('app', {
  state: () => ({
    ready: false,
    info: null as AppInfo | null,
    theme: 'light' as ThemeName,
    error: '',
  }),

  getters: {
    version: (state) => state.info?.version ?? '0.0.0',
    isDark: (state) => state.theme === 'dark',
  },

  actions: {
    async initialize() {
      try {
        const info = await rpc.invoke('app.ready')
        this.info = info
        this.applyTheme(info.theme)
        this.ready = true
        this.error = ''
        window.__devenvReady = true

        rpc.on('theme.changed', (payload) => {
          this.applyTheme(payload.theme ?? (payload.dark ? 'dark' : 'light'))
        })
      } catch (error) {
        this.ready = false
        this.error = `Bridge 初始化失败：${error instanceof Error ? error.message : String(error)}`
        throw error
      }
    },

    applyTheme(theme: ThemeName) {
      this.theme = theme
      document.documentElement.dataset.theme = theme
      document.documentElement.classList.toggle('dark', theme === 'dark')
    },

    async setTheme(dark: boolean) {
      const result = await rpc.invoke('theme.set', { dark })
      this.applyTheme(result.theme)
      if (this.info) {
        this.info.dark = result.dark
        this.info.theme = result.theme
      }
      return result
    },
  },
})
