<script setup lang="ts">
import { useRouter } from 'vue-router'

defineProps<{
  title: string
  description?: string
  testId: string
}>()

const router = useRouter()
</script>

<template>
  <section class="tool-page" :data-testid="testId">
    <header class="page-header">
      <div>
        <h1>{{ title }}</h1>
        <p v-if="description">{{ description }}</p>
      </div>
      <el-button @click="router.push('/')">返回首页</el-button>
    </header>
    <slot />
  </section>
</template>

<style scoped>
.tool-page {
  display: flex;
  flex-direction: column;
  gap: 14px;
  max-width: 1180px;
  margin: 0 auto;
}

.page-header {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: 20px;
}

.page-header h1 {
  margin: 0 0 6px;
  font-size: 22px;
  font-weight: 650;
}

.page-header p {
  margin: 0;
  max-width: 820px;
  color: var(--text-secondary);
  line-height: 1.6;
}
</style>
