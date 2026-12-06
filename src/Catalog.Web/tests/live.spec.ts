import { expect, test, type Page, type WebSocketRoute } from '@playwright/test'
import { applyCategory, business, cards, catalogResponse, marketing, moveCards, product, requestPath, restoreCards, signInAdmin } from './flows'

type Trace = {
  at: number
  kind: 'frame' | 'handshake' | 'request' | 'response' | 'screen' | 'admin'
  path?: string
  status?: number
  detail?: string
}

function observe(page: Page, started: number) {
  const trace: Trace[] = []
  const mark = (kind: Trace['kind'], evidence: Omit<Trace, 'at' | 'kind'> = {}) => {
    trace.push({ at: Date.now() - started, kind, ...evidence })
  }
  page.on('websocket', socket => {
    if (new URL(socket.url()).pathname !== '/hubs/catalog') return
    socket.on('framereceived', frame => {
      for (const message of frame.payload.toString().split('\x1e').filter(Boolean)) {
        const value: { type?: number; target?: string; error?: string } = JSON.parse(message)
        if (value.type === 1 && value.target === 'CatalogChanged') {
          mark('frame', { path: '/hubs/catalog', detail: 'CatalogChanged' })
        }
        if (!value.type && !value.error) mark('handshake', { path: '/hubs/catalog' })
      }
    })
  })
  page.on('request', request => {
    if (new URL(request.url()).pathname === '/api/catalog') mark('request', { path: requestPath(request.url()) })
  })
  page.on('response', response => {
    if (catalogResponse(response)) mark('response', { path: requestPath(response.url()), status: response.status() })
  })
  return { trace, mark }
}

test('a real SignalR frame refreshes the applied branch before recovery polling', async ({ page, browser, baseURL }, proof) => {
  const adminContext = await browser.newContext({ baseURL })
  const admin = await adminContext.newPage()
  await signInAdmin(admin)

  let moved = false
  const started = Date.now()
  const { trace, mark } = observe(page, started)
  try {
    await page.goto('/')
    await expect.poll(() => trace.some(entry => entry.kind === 'handshake')).toBe(true)
    await expect(product(page)).toBeVisible()
    await applyCategory(page, business)
    await expect(page.getByText('3 products', { exact: true })).toBeVisible()
    const focusCounter = await page.evaluateHandle(() => {
      const counts = { focus: 0, visibility: 0 }
      window.addEventListener('focus', () => counts.focus += 1)
      document.addEventListener('visibilitychange', () => counts.visibility += 1)
      return counts
    })
    const appliedPath = '/api/catalog' + new URL(page.url()).search
    const beforeWrite = trace.length
    const response = await moveCards(admin, marketing, () => { moved = true })
    mark('admin', { path: requestPath(response.url()), status: response.status(), detail: `${business} → ${marketing}` })
    await expect(product(page)).toHaveCount(0)
    await expect(page.getByText('2 products', { exact: true })).toBeVisible()
    mark('screen', { detail: '2 products; Business Cards absent' })

    const afterWrite = trace.slice(beforeWrite)
    const push = afterWrite.findIndex(item => item.kind === 'frame')
    expect(push).toBeGreaterThanOrEqual(0)
    const read = afterWrite.findIndex(item => item.kind === 'request' && item.path === appliedPath)
    expect(read).toBeGreaterThan(push)
    const responseIndex = afterWrite.findIndex(item => item.kind === 'response' && item.path === appliedPath && item.status === 200)
    expect(responseIndex).toBeGreaterThan(read)
    expect(afterWrite.at(-1)?.at).toBeLessThan(30_000)
    expect(await focusCounter.jsonValue()).toEqual({ focus: 0, visibility: 0 })
    await proof.attach('signalr-frame-to-render', { body: JSON.stringify(trace, null, 2), contentType: 'application/json' })
    await proof.attach('business-essentials-after-move', {
      body: await page.screenshot({ animations: 'disabled' }), contentType: 'image/png',
    })

    await applyCategory(page, marketing)
    await expect(product(page)).toBeVisible()
    await expect(page.getByText('4 products', { exact: true })).toBeVisible()
    mark('screen', { detail: '4 products; Business Cards present in Marketing Materials' })
    await proof.attach('cross-branch-result', { body: JSON.stringify(trace.slice(-5), null, 2), contentType: 'application/json' })
  } finally {
    if (moved) await restoreCards(admin)
    await adminContext.close()
  }
})

test('an item moved during a pending stale detail response cannot open', async ({ page, browser, baseURL }, proof) => {
  const adminContext = await browser.newContext({ baseURL })
  const admin = await adminContext.newPage()
  await signInAdmin(admin)
  let moved = false
  const started = Date.now()
  const { trace, mark } = observe(page, started)
  try {
    await page.goto('/')
    await expect.poll(() => trace.some(entry => entry.kind === 'handshake')).toBe(true)
    await expect(product(page)).toBeVisible()
    await applyCategory(page, business)
    await expect(page.getByText('3 products', { exact: true })).toBeVisible()

    let release: () => void = () => {}
    let observed: () => void = () => {}
    const staleReady = new Promise<void>(resolve => { observed = resolve })
    const delay = new Promise<void>(resolve => { release = resolve })
    const applied = new URL(page.url()).search
    await page.route(url => url.pathname === '/api/catalog' && url.search === applied, async route => {
      const stale = await route.fetch()
      const body: { products: { name: string }[] } = await stale.json()
      expect(body.products.some(item => item.name === cards)).toBe(true)
      observed()
      await delay
      await route.fulfill({ response: stale })
    }, { times: 1 })

    try {
      await product(page).click()
      await staleReady
      const beforeWrite = trace.length
      await moveCards(admin, marketing, () => { moved = true })
      await expect.poll(() => trace.slice(beforeWrite).some(entry => entry.kind === 'frame')).toBe(true)
    } finally {
      release()
    }
    await expect(page.getByText('The product is no longer in your results.')).toBeVisible()
    await expect(page.getByRole('dialog', { name: cards })).toHaveCount(0)
    await expect(product(page)).toHaveCount(0)
    mark('screen', { detail: 'Stale product details withheld' })
    await proof.attach('post-click-refresh', { body: JSON.stringify(trace, null, 2), contentType: 'application/json' })
  } finally {
    if (moved) await restoreCards(admin)
    await adminContext.close()
  }
})

test('reconnecting catches up with a write made while the storefront was disconnected', async ({ page, browser, baseURL }, proof) => {
  const adminContext = await browser.newContext({ baseURL })
  const admin = await adminContext.newPage()
  await signInAdmin(admin)

  const started = Date.now()
  const { trace, mark } = observe(page, started)
  let connection: WebSocketRoute | undefined
  let blocked = false
  let moved = false
  await page.routeWebSocket(url => url.pathname === '/hubs/catalog', socket => {
    socket.connectToServer()
    connection = socket
  })
  await page.route(url => url.pathname === '/hubs/catalog/negotiate', route => blocked ? route.abort() : route.continue())

  try {
    await page.goto('/')
    await expect.poll(() => trace.filter(entry => entry.kind === 'handshake').length).toBe(1)
    await expect(product(page)).toBeVisible()
    await applyCategory(page, business)
    await expect(page.getByText('3 products', { exact: true })).toBeVisible()
    blocked = true
    await connection?.close({ code: 1012, reason: 'Proof: connection interrupted' })
    const beforeWrite = trace.length
    await moveCards(admin, marketing, () => { moved = true })
    mark('admin', { detail: 'Moved while visitor transport was disconnected' })
    await expect(product(page)).toBeVisible()
    expect(trace.slice(beforeWrite).filter(entry => entry.kind === 'frame')).toHaveLength(0)

    blocked = false
    await expect.poll(() => trace.filter(entry => entry.kind === 'handshake').length, { timeout: 15_000 }).toBe(2)
    await expect(product(page)).toHaveCount(0)
    await expect(page.getByText('2 products', { exact: true })).toBeVisible()
    mark('screen', { detail: 'Business Cards absent after reconnect' })
    expect(trace.at(-1)?.at).toBeLessThan(30_000)
    await proof.attach('reconnect-and-reconciliation', { body: JSON.stringify(trace, null, 2), contentType: 'application/json' })
  } finally {
    blocked = false
    if (moved) await restoreCards(admin)
    await adminContext.close()
  }
})

test('a failed notification-triggered read retries the applied filter', async ({ page, browser, baseURL }, proof) => {
  const adminContext = await browser.newContext({ baseURL })
  const admin = await adminContext.newPage()
  await signInAdmin(admin)
  const started = Date.now()
  const { trace, mark } = observe(page, started)
  let moved = false

  try {
    await page.goto('/')
    await expect.poll(() => trace.some(entry => entry.kind === 'handshake')).toBe(true)
    await expect(product(page)).toBeVisible()
    await applyCategory(page, business)
    await expect(page.getByText('3 products', { exact: true })).toBeVisible()
    const appliedPath = '/api/catalog' + new URL(page.url()).search
    await page.route(url => requestPath(url.toString()) === appliedPath, route =>
      route.fulfill({ status: 503, json: { code: 'catalog_busy' }, contentType: 'application/problem+json' }),
      { times: 1 },
    )
    const beforeWrite = trace.length
    await moveCards(admin, marketing, () => { moved = true })
    await expect(product(page)).toHaveCount(0)
    mark('screen', { detail: 'Business Cards absent after retry' })
    const afterWrite = trace.slice(beforeWrite)
    const push = afterWrite.findIndex(entry => entry.kind === 'frame')
    const failed = afterWrite.findIndex(entry => entry.kind === 'response' && entry.path === appliedPath && entry.status === 503)
    const retried = afterWrite.findIndex(entry => entry.kind === 'response' && entry.path === appliedPath && entry.status === 200)
    expect(push).toBeGreaterThanOrEqual(0)
    expect(failed).toBeGreaterThan(push)
    expect(retried).toBeGreaterThan(failed)
    expect(afterWrite.at(-1)?.at).toBeLessThan(30_000)
    await proof.attach('transport-retry', { body: JSON.stringify(afterWrite, null, 2), contentType: 'application/json' })
  } finally {
    if (moved) await restoreCards(admin)
    await adminContext.close()
  }
})
