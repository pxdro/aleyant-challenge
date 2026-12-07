import { computed, type Ref } from 'vue'
import { queryOptions, useQuery } from '@tanstack/vue-query'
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

function readCatalog(ids: readonly string[], signal: AbortSignal) {
  const query = new URLSearchParams()
  for (const id of ids) query.append('categoryId', id)
  return request<Catalog>(`/api/catalog${query.size ? `?${query}` : ''}`, { signal })
}

export function useCatalog(scope: string, ids: Readonly<Ref<readonly string[]>>) {
  const scopeKey = ['catalog', scope] as const
  const options = computed(() => {
    const selected = ids.value
    return queryOptions({
      queryKey: [...scopeKey, selected] as const,
      queryFn: ({ signal }) => readCatalog(selected, signal),
    })
  })
  const query = useQuery(options)
  return { options, query, scopeKey }
}

export function categoryPath(id: string, categories: ReadonlyMap<string, Category>) {
  const names: string[] = []
  for (let node = categories.get(id); node; node = node.parentId ? categories.get(node.parentId) : undefined) {
    names.unshift(node.name)
  }
  return names.join(' / ')
}
