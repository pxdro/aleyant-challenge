<script setup lang="ts">
import { computed } from 'vue'
import { selectionStatus, type CategoryNode } from './selection'

const props = defineProps<{
  node: CategoryNode
  selected: ReadonlySet<string>
  expanded: ReadonlySet<string>
  nodes: ReadonlyMap<string, CategoryNode>
}>()
const emit = defineEmits<{ select: [id: string]; expand: [id: string] }>()
const status = computed(() => selectionStatus(props.node.id, props.selected, props.nodes))
const inputId = computed(() => `filter-${props.node.id}`)
</script>

<template>
  <li>
    <div class="filter-row" :data-category="node.id">
      <button
        v-if="node.children.length"
        class="branch-expand"
        type="button"
        :aria-expanded="expanded.has(node.id)"
        :aria-label="`${expanded.has(node.id) ? 'Collapse' : 'Expand'} ${node.name}`"
        @click="emit('expand', node.id)"
      >
        <span aria-hidden="true">{{ expanded.has(node.id) ? '⌄' : '›' }}</span>
      </button>
      <span v-else class="branch-spacer" aria-hidden="true"></span>
      <input
        :id="inputId"
        type="checkbox"
        :checked="status === 'checked'"
        :indeterminate.prop="status === 'mixed'"
        @change="emit('select', node.id)"
      >
      <label :for="inputId">{{ node.name }}</label>
    </div>
    <ul v-if="node.children.length && expanded.has(node.id)">
      <CategoryBranch
        v-for="child in node.children"
        :key="child.id"
        :node="child"
        :selected="selected"
        :expanded="expanded"
        :nodes="nodes"
        @select="emit('select', $event)"
        @expand="emit('expand', $event)"
      />
    </ul>
  </li>
</template>
