<script setup lang="ts">
import { computed, nextTick, onScopeDispose, ref, shallowRef } from 'vue'
import { useQuery, useQueryClient } from '@tanstack/vue-query'
import { categoryPath, useCatalog } from '../catalog/catalog'
import { useSession, type Account } from '../session/session'
import ActionDialog from './ActionDialog.vue'
import CatalogPanel from './CatalogPanel.vue'
import UsersPanel from './UsersPanel.vue'
import { isUserAction, saveAction, type Action, type Fields } from './commands'

const props = defineProps<{ account: Account; available: boolean }>()
const session = useSession()
const client = useQueryClient()
const generation = session.current.value?.generation
const { query: catalog, scopeKey } = useCatalog(`admin-${generation}`, ref([]))
const directoryKey = ['admin-users', generation] as const
const users = useQuery({
  queryKey: directoryKey,
  enabled: computed(() => props.available),
  queryFn: ({ signal }) => session.protectedRequest<Account[]>('/api/admin/users', { signal }),
})
const categoryOptions = computed(() => {
  const categories = catalog.data.value?.categories ?? []
  const map = new Map(categories.map(category => [category.id, category]))
  return categories.map(category => ({ id: category.id, label: categoryPath(category.id, map) }))
    .sort((first, second) => first.label.localeCompare(second.label, 'en'))
})

const action = shallowRef<Action>()
const trigger = shallowRef<HTMLElement>()
const notice = ref('')
let needsCatalogRefresh = false
let needsDirectoryRefresh = false

function open(next: Action) {
  trigger.value = document.activeElement instanceof HTMLElement ? document.activeElement : undefined
  notice.value = ''
  action.value = next
}

async function finish() {
  const currentAction = action.value
  action.value = undefined
  await nextTick()
  if (trigger.value?.isConnected) {
    trigger.value.focus()
  } else {
    const section = currentAction && isUserAction(currentAction) ? 'users'
      : currentAction?.kind.endsWith('-product') ? 'products' : 'categories'
    document.getElementById(`admin-${section}`)?.focus()
  }
}

async function save(
  action: Action,
  fields: Fields,
  intent: (payload: object) => string,
  signal: AbortSignal,
) {
  const userAction = isUserAction(action)
  const query = userAction ? users : catalog
  try {
    if (userAction ? needsDirectoryRefresh : needsCatalogRefresh) {
      await query.refetch({ throwOnError: true })
      signal.throwIfAborted()
    }
    await saveAction(session.protectedRequest, action, fields, intent, signal)
    signal.throwIfAborted()
  } catch (error) {
    if (!signal.aborted) {
      if (userAction) needsDirectoryRefresh = true
      else needsCatalogRefresh = true
      if (props.available) void query.refetch()
    }
    throw error
  }
  if (userAction) needsDirectoryRefresh = false
  else needsCatalogRefresh = false

  if (userAction && action.account.id === props.account.id &&
    (action.kind === 'delete-user' || fields.role !== props.account.role)) {
    session.clear()
    return
  }
  notice.value = action.kind.startsWith('delete-') ? 'Deleted.' : 'Changes saved.'
  if (props.available) void query.refetch()
}

onScopeDispose(() => {
  const directory = { queryKey: directoryKey, exact: true }
  const privateCatalog = { queryKey: scopeKey }
  void client.cancelQueries(directory)
  void client.cancelQueries(privateCatalog)
  client.removeQueries(directory)
  client.removeQueries(privateCatalog)
})
</script>

<template>
  <section v-if="available" class="site-width admin-shell">
    <div class="admin-title">
      <h1>Catalog administration</h1>
      <p class="muted">Manage categories, products, and user access.</p>
    </div>
    <div v-if="notice" class="inline-notice" role="status">{{ notice }}</div>
    <CatalogPanel
      :catalog="catalog.data.value"
      :loading="catalog.isPending.value"
      :failed="catalog.isError.value"
      :fetching="catalog.isFetching.value"
      @retry="catalog.refetch()"
      @action="open"
    />
    <UsersPanel
      :users="users.data.value"
      :loading="users.isPending.value"
      :failed="users.isError.value"
      :fetching="users.isFetching.value"
      @retry="users.refetch()"
      @action="open"
    />
  </section>
  <ActionDialog
    v-if="action"
    :action="action"
    :categories="categoryOptions"
    :available="available"
    :save="save"
    @closed="finish"
  />
</template>
