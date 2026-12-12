<script setup lang="ts">
import type { PreviewTreeNode } from './tree'

defineProps<{
  node: PreviewTreeNode
  depth: number
  selectedPath: string
}>()

const emit = defineEmits<{
  toggle: [node: PreviewTreeNode]
  select: [node: PreviewTreeNode]
}>()
</script>

<template>
  <li class="tree-item">
    <div
      class="tree-row"
      :class="{ selected: !node.isDirectory && node.fullPath === selectedPath }"
      :style="{ paddingLeft: `${depth * 14 + 8}px` }"
      :title="node.fullPath"
      @click="node.isDirectory ? emit('toggle', node) : emit('select', node)"
    >
      <span class="tree-chevron" :class="{ hidden: !node.isDirectory }">
        {{ node.isDirectory ? (node.expanded ? '▾' : '▸') : '' }}
      </span>
      <span class="tree-dot" :class="{ folder: node.isDirectory }" />
      <span class="tree-name" :class="{ folder: node.isDirectory }">{{ node.name }}</span>
      <span v-if="node.loading" class="tree-loading">…</span>
    </div>

    <ul v-if="node.isDirectory && node.expanded && node.children" class="tree-children">
      <FileTreeNode
        v-for="child in node.children"
        :key="child.fullPath"
        :node="child"
        :depth="depth + 1"
        :selected-path="selectedPath"
        @toggle="emit('toggle', $event)"
        @select="emit('select', $event)"
      />
      <li
        v-if="node.truncated"
        class="tree-truncated"
        :style="{ paddingLeft: `${(depth + 1) * 14 + 8}px` }"
      >
        仅显示前 500 项
      </li>
    </ul>
  </li>
</template>

<style scoped>
.tree-item,
.tree-children {
  margin: 0;
  padding: 0;
  list-style: none;
}

.tree-row {
  display: flex;
  align-items: center;
  gap: 6px;
  height: 24px;
  padding-right: 8px;
  border-radius: 4px;
  color: var(--text-secondary);
  font-size: 12px;
  white-space: nowrap;
  cursor: default;
  user-select: none;
}

.tree-row:hover {
  background: var(--hover);
  color: var(--text);
}

.tree-row.selected {
  background: var(--accent-soft);
  color: var(--accent);
}

.tree-chevron {
  flex-shrink: 0;
  width: 10px;
  color: var(--text-muted);
  font-size: 10px;
  text-align: center;
}

.tree-chevron.hidden {
  visibility: hidden;
}

.tree-dot {
  flex-shrink: 0;
  width: 6px;
  height: 6px;
  border-radius: 2px;
  background: var(--text-muted);
}

.tree-dot.folder {
  background: var(--accent);
}

.tree-name {
  overflow: hidden;
  text-overflow: ellipsis;
}

.tree-name.folder {
  color: var(--text);
  font-weight: 600;
}

.tree-loading {
  color: var(--text-muted);
}

.tree-truncated {
  height: 22px;
  color: var(--text-muted);
  font-size: 11px;
  line-height: 22px;
}
</style>
