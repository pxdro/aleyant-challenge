import { computed, type Ref } from 'vue'
import { useQuery } from '@tanstack/vue-query'
import { request } from '../http'

export interface Category {
  id: string
  name: string
  parentId?: string
}

export interface Product {
  id: string
  categoryId: string
  name: string
  description: string
  priceRange: string
  imageUrl?: string
}

export interface Catalog {
  categories: Category[]
  products: Product[]
}

export function readCatalog(ids: readonly string[], signal: AbortSignal) {
  const query = new URLSearchParams()
  for (const id of ids) query.append('categoryId', id)
  return request<Catalog>(`/api/catalog${query.size ? `?${query}` : ''}`, { signal })
}

export function useCatalog(scope: string, ids: Readonly<Ref<readonly string[]>>) {
  const key = computed(() => ['catalog', scope, ids.value] as const)
  const query = useQuery({
    queryKey: key,
    queryFn: ({ signal, queryKey }) => readCatalog(queryKey[2], signal),
  })
  return { key, query }
}

export function categoryPath(id: string, categories: ReadonlyMap<string, Category>) {
  const names: string[] = []
  for (let node = categories.get(id); node; node = node.parentId ? categories.get(node.parentId) : undefined) {
    names.unshift(node.name)
  }
  return names.join(' / ')
}
