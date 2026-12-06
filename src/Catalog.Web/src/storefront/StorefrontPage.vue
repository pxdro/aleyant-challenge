<script setup lang="ts">
import { computed, nextTick, ref, useTemplateRef } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import Dialog from 'primevue/dialog'
import { RequestError } from '../http'
import { categoryPath } from '../catalog/catalog'
import CategoryFilter from './CategoryFilter.vue'
import ProductImage from './ProductImage.vue'
import { useFreshCatalog } from './useFreshCatalog'

const route = useRoute()
const router = useRouter()
const applied = computed(() => {
  const parameter = route.query.categoryId
  const values = Array.isArray(parameter) ? parameter : parameter === undefined ? [] : [parameter]
  return [...new Set(values.map(id => (id ?? '').toLowerCase()))].sort()
})

const { query, openId, validatingId, notice, inspect, refresh } = useFreshCatalog(applied)
const { data, isPending, isError, isFetching, error } = query
const categories = computed(() => data.value?.categories ?? [])
const products = computed(() => data.value?.products ?? [])
const categoryMap = computed(() => new Map(categories.value.map(category => [category.id, category])))
const selectedNames = computed(() => applied.value.map(id => categoryMap.value.get(id)?.name ?? 'Unavailable category'))
const openProduct = computed(() => openId.value ? products.value.find(product => product.id === openId.value) : undefined)
const visibleDetails = computed({
  get: () => Boolean(openProduct.value),
  set: (visible: boolean) => { if (!visible) openId.value = undefined },
})
const filter = useTemplateRef<InstanceType<typeof CategoryFilter>>('filter')
const lastTrigger = ref<HTMLElement>()

function apply(ids: string[]) {
  const query = { ...route.query, categoryId: ids.length ? ids.sort() : undefined }
  void router.push({ path: '/', query })
}

function openDetails(id: string, event: MouseEvent) {
  if (event.currentTarget instanceof HTMLElement) lastTrigger.value = event.currentTarget
  inspect(id)
}

async function focusAfterClose() {
  await nextTick()
  if (lastTrigger.value?.isConnected) lastTrigger.value.focus()
  else filter.value?.focus()
}
</script>

<template>
  <section class="store-hero">
    <div class="site-width hero-content">
      <div>
        <h1>Print for every<br class="hero-break"> project<span>.</span></h1>
        <p>Explore business essentials, marketing materials, and specialty print products.</p>
      </div>
      <div class="hero-art" aria-hidden="true">
        <span class="hero-swatch hero-swatch-lilac"></span>
        <span class="hero-swatch hero-swatch-yellow"></span>
        <span class="hero-swatch hero-swatch-orange"></span>
      </div>
    </div>
  </section>

  <section class="site-width catalog-section" aria-labelledby="catalog-heading">
    <div class="catalog-toolbar">
      <div>
        <h2 id="catalog-heading">Browse products</h2>
        <p v-if="data" class="muted" aria-live="polite">{{ products.length }} {{ products.length === 1 ? 'product' : 'products' }}</p>
      </div>
      <CategoryFilter ref="filter" :categories="categories" :applied="applied" @apply="apply" />
    </div>
    <ul v-if="data && selectedNames.length" class="applied-tags" aria-label="Applied categories">
      <li v-for="(name, index) in selectedNames" :key="applied[index]">{{ name }}</li>
    </ul>

    <p v-if="notice" class="inline-notice" role="status">{{ notice }}</p>
    <div v-if="isError" class="screen-state" role="alert">
      <p>{{ error instanceof RequestError && error.status === 400 ? 'This category filter is invalid.' : 'The catalog could not be refreshed.' }}</p>
      <button class="button button-outline" type="button" :disabled="isFetching" @click="refresh">Retry</button>
      <button v-if="applied.length" class="text-button" type="button" @click="apply([])">Clear filters</button>
    </div>
    <p v-if="isPending && !isError" class="screen-state" role="status">Loading products…</p>
    <p v-else-if="data && products.length === 0" class="screen-state">No products match these categories.</p>

    <ul class="product-grid" aria-label="Products">
      <li v-for="(product, index) in products" :key="product.id" class="product-card">
        <button class="product-button" type="button" :aria-label="`View ${product.name}`" @click="openDetails(product.id, $event)">
          <ProductImage :name="product.name" :image-url="product.imageUrl" :tone="index" />
          <div class="product-content">
            <p class="product-category">{{ categoryMap.get(product.categoryId)?.name }}</p>
            <h3>{{ product.name }}</h3>
            <div class="product-meta">
              <span>{{ product.priceRange }}</span>
              <span class="product-arrow" aria-hidden="true">↗</span>
            </div>
          </div>
        </button>
      </li>
    </ul>
    <p v-if="validatingId" class="screen-reader-only" role="status">Checking product availability…</p>
  </section>

  <Dialog
    v-model:visible="visibleDetails"
    :header="openProduct?.name"
    modal
    :draggable="false"
    :pt="{ root: { class: 'product-dialog' } }"
    @after-hide="focusAfterClose"
  >
    <div v-if="openProduct" class="product-detail">
      <ProductImage :name="openProduct.name" :image-url="openProduct.imageUrl" :tone="2" />
      <div>
        <p class="product-category">{{ categoryPath(openProduct.categoryId, categoryMap) }}</p>
        <p>{{ openProduct.description }}</p>
        <strong>{{ openProduct.priceRange }}</strong>
      </div>
    </div>
  </Dialog>
</template>
