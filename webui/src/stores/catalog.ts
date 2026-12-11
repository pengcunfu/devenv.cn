import { defineStore } from 'pinia'
import { rpc } from '@/bridge/rpc'
import type { Catalog, CatalogItem } from '@/bridge/contracts'

export const useCatalogStore = defineStore('catalog', {
  state: () => ({
    catalog: null as Catalog | null,
    loading: false,
    error: '',
  }),

  getters: {
    groups: (state) => state.catalog?.groups ?? [],
    items(state): CatalogItem[] {
      return (state.catalog?.groups ?? []).flatMap((group) =>
        group.categories.flatMap((category) => category.items),
      )
    },
    toolCount: (state) => state.catalog?.toolCount ?? 0,
  },

  actions: {
    async load() {
      this.loading = true
      try {
        this.catalog = await rpc.invoke('catalog.get')
        this.error = ''
      } catch (error) {
        this.error = `加载工具目录失败：${error instanceof Error ? error.message : String(error)}`
      } finally {
        this.loading = false
      }
    },
  },
})
