import { onScopeDispose, ref, watch, type Ref } from 'vue'
import { useQueryClient } from '@tanstack/vue-query'
import { readCatalog, useCatalog } from '../catalog/catalog'
import { RequestError } from '../http'
import { useLiveCatalog } from './useLiveCatalog'

export function useFreshCatalog(ids: Readonly<Ref<readonly string[]>>) {
  const client = useQueryClient()
  const { query, key } = useCatalog('storefront', ids)
  const openId = ref<string>()
  const validatingId = ref<string>()
  const notice = ref('')
  let pending = false
  let running = false
  let stopped = false
  let retryCount = 0
  let retryTimer: ReturnType<typeof setTimeout> | undefined

  function refresh() {
    if (stopped) return
    clearTimeout(retryTimer)
    retryCount = 0
    pending = true
    void drain()
  }

  async function drain() {
    if (running) return
    running = true

    while (pending && !stopped) {
      pending = false
      const requestedKey = key.value
      const productId = validatingId.value
      try {
        // A pre-existing read may have started before the click or invalidation.
        await client.cancelQueries({ queryKey: requestedKey, exact: true })
        if (stopped || requestedKey !== key.value) continue
        const catalog = await client.fetchQuery({
          queryKey: requestedKey,
          queryFn: ({ signal }) => readCatalog(requestedKey[2], signal),
        })
        if (stopped || requestedKey !== key.value) continue
        retryCount = 0
        if (pending) continue

        if (openId.value && !catalog.products.some(product => product.id === openId.value)) {
          openId.value = undefined
          notice.value = 'The product is no longer in your results.'
        }
        if (productId && productId === validatingId.value) {
          validatingId.value = undefined
          if (catalog.products.some(product => product.id === productId)) openId.value = productId
          else notice.value = 'The product is no longer in your results.'
        }
      } catch (error) {
        if (stopped || requestedKey !== key.value || pending) continue
        const transient = !(error instanceof RequestError) || error.status >= 500
        if (transient && retryCount < 2) {
          retryCount += 1
          retryTimer = setTimeout(() => {
            pending = true
            void drain()
          }, retryCount * 400)
        } else if (productId === validatingId.value && productId) {
          validatingId.value = undefined
          notice.value = 'Product availability could not be checked. Please try again.'
        }
      }
    }

    running = false
  }

  function inspect(id: string) {
    notice.value = ''
    validatingId.value = id
    refresh()
  }

  watch(key, () => {
    clearTimeout(retryTimer)
    validatingId.value = undefined
    openId.value = undefined
    notice.value = ''
  }, { flush: 'sync' })

  useLiveCatalog(refresh)
  onScopeDispose(() => {
    stopped = true
    clearTimeout(retryTimer)
    void client.cancelQueries({ queryKey: ['catalog', 'storefront'] })
  })

  return { query, openId, validatingId, notice, inspect, refresh }
}
