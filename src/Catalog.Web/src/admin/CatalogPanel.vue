<script setup lang="ts">
import { computed } from 'vue'
import { categoryPath, type Catalog } from '../catalog/catalog'
import type { CatalogAction } from './commands'

const props = defineProps<{
  catalog?: Catalog
  loading: boolean
  failed: boolean
  fetching: boolean
}>()
const emit = defineEmits<{ retry: []; action: [action: CatalogAction] }>()
const categoryMap = computed(() => new Map(props.catalog?.categories.map(category => [category.id, category])))
const categories = computed(() => (props.catalog?.categories ?? [])
  .map(category => ({ category, path: categoryPath(category.id, categoryMap.value) }))
  .sort((first, second) => first.path.localeCompare(second.path, 'en')))
</script>

<template>
  <div v-if="failed" class="screen-state" role="alert">
    <p>The catalog could not be refreshed.</p>
    <button class="button button-outline" type="button" :disabled="fetching" @click="emit('retry')">Retry catalog</button>
  </div>
  <p v-if="loading && !failed" class="screen-state" role="status">Loading catalog…</p>

  <template v-if="catalog">
    <section class="admin-panel" aria-labelledby="admin-categories">
      <div class="section-heading">
        <h2 id="admin-categories" tabindex="-1">Categories</h2>
        <button class="button button-primary" type="button" @click="emit('action', { kind: 'create-category' })">Add category</button>
      </div>
      <ul v-if="categories.length" class="admin-list" aria-label="Categories">
        <li v-for="{ category, path } in categories" :key="category.id">
          <div>
            <strong>{{ category.name }}</strong>
            <p v-if="category.parentId" class="muted">{{ path }}</p>
            <p v-else class="muted">Top level</p>
          </div>
          <div class="row-actions">
            <button class="text-button" type="button" :aria-label="`Rename category ${category.name}`" @click="emit('action', { kind: 'rename-category', category })">Rename</button>
            <button class="text-button" type="button" :aria-label="`Move category ${category.name}`" @click="emit('action', { kind: 'move-category', category })">Move</button>
            <button class="text-button text-danger" type="button" :aria-label="`Delete category ${category.name}`" @click="emit('action', { kind: 'delete-category', category })">Delete</button>
          </div>
        </li>
      </ul>
      <p v-else class="section-empty">No categories yet. Add one to organize products.</p>
    </section>

    <section class="admin-panel" aria-labelledby="admin-products">
      <div class="section-heading">
        <h2 id="admin-products" tabindex="-1">Products</h2>
        <button class="button button-primary" type="button" :disabled="!categories.length" @click="emit('action', { kind: 'create-product' })">Add product</button>
      </div>
      <ul v-if="catalog.products.length" class="admin-list" aria-label="Products">
        <li v-for="product in catalog.products" :key="product.id">
          <div>
            <strong>{{ product.name }}</strong>
            <p class="muted">{{ categoryPath(product.categoryId, categoryMap) }} <span aria-hidden="true">·</span> {{ product.priceRange }}</p>
          </div>
          <div class="row-actions">
            <button class="text-button" type="button" :aria-label="`Edit product ${product.name}`" @click="emit('action', { kind: 'edit-product', product })">Edit details</button>
            <button class="text-button" type="button" :aria-label="`Move product ${product.name}`" @click="emit('action', { kind: 'move-product', product })">Move</button>
            <button class="text-button text-danger" type="button" :aria-label="`Delete product ${product.name}`" @click="emit('action', { kind: 'delete-product', product })">Delete</button>
          </div>
        </li>
      </ul>
      <p v-else class="section-empty">{{ categories.length ? 'No products yet. Add a product to the catalog.' : 'Add a category before adding a product.' }}</p>
    </section>
  </template>
</template>
