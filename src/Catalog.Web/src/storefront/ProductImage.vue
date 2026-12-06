<script setup lang="ts">
import { computed, ref, watch } from 'vue'

const props = defineProps<{ name: string; imageUrl?: string; tone: number }>()
const failed = ref(false)
watch(() => props.imageUrl, () => { failed.value = false })

const source = computed(() => {
  if (!props.imageUrl) return
  try {
    const url = new URL(props.imageUrl)
    if (url.username || url.password) return
    if (url.protocol === 'http:' || url.protocol === 'https:') return url.href
  } catch {
    return undefined
  }
})
</script>

<template>
  <div class="product-image" :data-tone="tone % 6">
    <img
      v-if="source && !failed"
      :src="source"
      :alt="name"
      loading="lazy"
      referrerpolicy="no-referrer"
      @error="failed = true"
    >
    <div v-else class="print-sample" aria-hidden="true">
      <div class="sample-sheet sample-sheet-back"></div>
      <div class="sample-sheet sample-sheet-front">
        <span class="sample-symbol">✳</span>
        <span class="sample-text">{{ name }}</span>
        <span class="sample-lines"></span>
      </div>
    </div>
  </div>
</template>
