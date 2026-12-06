<script setup lang="ts">
import { computed, nextTick, ref, useTemplateRef, watch } from 'vue'
import Popover from 'primevue/popover'
import type { Category } from '../catalog/catalog'
import CategoryBranch from './CategoryBranch.vue'
import { categoryTree, toggleBranch } from './selection'

const props = defineProps<{ categories: Category[]; applied: readonly string[] }>()
const emit = defineEmits<{ apply: [ids: string[]] }>()
const tree = computed(() => categoryTree(props.categories))
const draft = ref(new Set<string>())
const expanded = ref(new Set<string>())
const open = ref(false)
const unavailable = computed(() => [...draft.value].filter(id => !tree.value.nodes.has(id)))
const trigger = useTemplateRef<HTMLButtonElement>('trigger')
const applyButton = useTemplateRef<HTMLButtonElement>('applyButton')
const options = useTemplateRef<HTMLUListElement>('options')
const overlay = useTemplateRef<InstanceType<typeof Popover>>('overlay')

function toggle(event: MouseEvent) {
  if (open.value) {
    overlay.value?.hide()
    return
  }
  draft.value = new Set(props.applied)
  expanded.value = new Set(tree.value.roots.map(node => node.id))
  overlay.value?.show(event)
}

function onShow() {
  open.value = true
  void nextTick(() => (options.value?.querySelector('input') ?? applyButton.value)?.focus())
}

function onHide() {
  open.value = false
  void nextTick(() => trigger.value?.focus())
}

function toggleExpanded(id: string) {
  const next = new Set(expanded.value)
  if (next.has(id)) next.delete(id)
  else next.add(id)
  expanded.value = next
}

function apply() {
  overlay.value?.hide()
  emit('apply', [...draft.value])
}

watch(() => props.applied, () => {
  if (open.value) overlay.value?.hide()
})

watch(() => props.categories, async () => {
  if (!open.value) return
  const active = document.activeElement
  if (!active || !options.value?.contains(active)) return
  await nextTick()
  if (!active.isConnected) (options.value?.querySelector('input') ?? applyButton.value)?.focus()
})

defineExpose({ focus: () => trigger.value?.focus() })
</script>

<template>
  <button
    ref="trigger"
    type="button"
    class="button button-outline filter-trigger"
    aria-haspopup="dialog"
    :aria-expanded="open"
    @click="toggle"
  >
    <span class="filter-icon" aria-hidden="true">☷</span>
    Categories
    <span v-if="applied.length" class="selection-count" aria-hidden="true">{{ applied.length }}</span>
    <span class="chevron" aria-hidden="true">⌄</span>
  </button>
  <Popover
    ref="overlay"
    aria-label="Filter categories"
    :pt="{ root: { class: 'category-popover' } }"
    @show="onShow"
    @hide="onHide"
  >
    <div class="filter-panel">
      <h2>Filter categories</h2>
      <p>Choose one or more branches, then apply.</p>
      <ul v-if="tree.roots.length" ref="options" class="filter-tree" aria-label="Catalog categories">
        <CategoryBranch
          v-for="node in tree.roots"
          :key="node.id"
          :node="node"
          :selected="draft"
          :nodes="tree.nodes"
          :expanded="expanded"
          @select="draft = toggleBranch($event, draft, tree.nodes)"
          @expand="toggleExpanded"
        />
      </ul>
      <p v-else>No categories are available.</p>
      <div v-if="unavailable.length" class="filter-unavailable">
        <p>{{ unavailable.length }} selected {{ unavailable.length === 1 ? 'category is' : 'categories are' }} unavailable.</p>
        <button type="button" class="text-button" @click="draft = new Set([...draft].filter(id => tree.nodes.has(id)))">
          Remove unavailable
        </button>
      </div>
      <div class="filter-actions">
        <button class="text-button" type="button" :disabled="!draft.size" @click="draft = new Set()">Clear</button>
        <button ref="applyButton" class="button button-primary" type="button" @click="apply">Apply</button>
      </div>
    </div>
  </Popover>
</template>
