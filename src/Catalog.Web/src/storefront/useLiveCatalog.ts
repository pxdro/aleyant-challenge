import { onScopeDispose } from 'vue'
import { HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr'

export function useLiveCatalog(refresh: () => void) {
  const connection = new HubConnectionBuilder()
    .withUrl('/hubs/catalog')
    .withAutomaticReconnect()
    .configureLogging(LogLevel.None)
    .build()
  let stopped = false
  let reconnect: ReturnType<typeof setTimeout> | undefined

  function retryStart() {
    if (!stopped) reconnect = setTimeout(() => void start(), 5_000)
  }

  async function start() {
    if (stopped || connection.state !== HubConnectionState.Disconnected) return
    try {
      await connection.start()
      if (!stopped) refresh()
    } catch {
      if (!stopped) {
        console.warn('Catalog updates could not connect. Retrying in 5 seconds.')
        retryStart()
      }
    }
  }

  function recoverVisible() {
    if (document.visibilityState === 'visible') refresh()
  }

  connection.on('CatalogChanged', refresh)
  connection.onreconnected(refresh)
  connection.onclose(retryStart)
  window.addEventListener('focus', recoverVisible)
  document.addEventListener('visibilitychange', recoverVisible)
  const recovery = setInterval(recoverVisible, 30_000)
  void start()

  onScopeDispose(() => {
    stopped = true
    clearInterval(recovery)
    clearTimeout(reconnect)
    document.removeEventListener('visibilitychange', recoverVisible)
    window.removeEventListener('focus', recoverVisible)
    connection.off('CatalogChanged', refresh)
    void connection.stop().catch(() => console.warn('Catalog updates could not disconnect.'))
  })
}
