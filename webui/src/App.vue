<script setup lang="ts">
import { onMounted } from 'vue'
import ShellLayout from '@/layouts/ShellLayout.vue'
import { useAppStore } from '@/stores/app'
import { useCatalogStore } from '@/stores/catalog'
import { useSettingsStore } from '@/stores/settings'
import { useSigXorSettingsStore } from '@/stores/sigxorSettings'

const app = useAppStore()
const catalog = useCatalogStore()
const settings = useSettingsStore()
const sigxor = useSigXorSettingsStore()

onMounted(async () => {
  try {
    await app.initialize()
  } finally {
    await Promise.allSettled([catalog.load(), settings.load(), sigxor.load()])
  }
})
</script>

<template>
  <ShellLayout />
</template>
