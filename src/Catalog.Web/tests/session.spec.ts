import { expect, test, type Page } from '@playwright/test'
import { signInAdmin } from './flows'

const storageKey = 'catalog-session'
const currentAccount = '/api/auth/me'
const directory = '/api/admin/users'

function hasSavedSession(page: Page) {
  return page.evaluate(key => sessionStorage.getItem(key) !== null, storageKey)
}

test('an Admin reload verifies the saved session before rendering protected data', async ({ page }, proof) => {
  await signInAdmin(page)
  let releaseCheck!: () => void
  const waiting = new Promise<void>(resolve => { releaseCheck = resolve })
  const requests: string[] = []
  page.on('request', request => {
    const path = new URL(request.url()).pathname
    if (path === currentAccount || path === directory) requests.push(path)
  })
  await page.route(`**${currentAccount}`, async route => {
    await waiting
    await route.continue()
  }, { times: 1 })

  try {
    await page.reload()
    await expect(page.getByRole('button', { name: 'Sign out' })).toBeVisible()
    await expect(page.getByRole('status')).toContainText('Checking access')
    await expect(page.getByRole('list', { name: 'Users' })).toHaveCount(0)
    await expect.poll(() => requests).toEqual([currentAccount])
    const payloadKeys = await page.evaluate(key => Object.keys(JSON.parse(sessionStorage.getItem(key)!)).sort(), storageKey)
    expect(payloadKeys).toEqual(['expiresAt', 'token'])
    const verified = page.waitForResponse(response => new URL(response.url()).pathname === currentAccount)
    releaseCheck()
    const status = (await verified).status()
    expect(status).toBe(200)
    await expect(page.getByRole('list', { name: 'Users' })).toBeVisible()
    expect(requests).toEqual([currentAccount, directory])
    await page.getByRole('button', { name: 'Sign out' }).click()
    expect(await hasSavedSession(page)).toBe(false)
    await page.goto('/admin')
    await expect(page.getByRole('link', { name: 'Go to sign in' })).toBeVisible()
    await proof.attach('session-reload-requests', {
      body: JSON.stringify({ requests, verifiedStatus: status, savedKeys: payloadKeys, removedOnSignOut: true }),
      contentType: 'application/json',
    })
  } finally {
    releaseCheck()
  }
})

test('a restored session survives a transient check and is erased on definitive rejection', async ({ page }, proof) => {
  await signInAdmin(page)
  const attempts: number[] = []
  await page.route(`**${currentAccount}`, route => {
    const status = attempts.length ? 401 : 503
    attempts.push(status)
    return route.fulfill({ status })
  })
  await page.reload()
  const accessError = page.getByRole('alert')
  await expect(accessError).toContainText('Administrator access could not be verified')
  await expect(page.getByRole('list', { name: 'Users' })).toHaveCount(0)
  expect(await hasSavedSession(page)).toBe(true)
  await accessError.getByRole('button', { name: 'Retry' }).click()
  await expect(page).toHaveURL(/\/login$/)
  expect(await hasSavedSession(page)).toBe(false)
  expect(attempts).toEqual([503, 401])
  await proof.attach('session-rejection-status', {
    body: JSON.stringify({ path: currentAccount, statuses: attempts, removedOnRejection: true }),
    contentType: 'application/json',
  })
})

test('reload drops an expired saved session without sending it', async ({ page }, proof) => {
  await signInAdmin(page)
  const expiresAt = await page.evaluate(key => JSON.parse(sessionStorage.getItem(key)!).expiresAt as number, storageKey)
  expect(Number.isFinite(expiresAt)).toBe(true)
  await page.clock.setFixedTime(expiresAt + 1)
  const requests: string[] = []
  page.on('request', request => {
    const path = new URL(request.url()).pathname
    if (path === currentAccount || path === directory) requests.push(path)
  })
  await page.reload()
  await expect(page.getByRole('link', { name: 'Go to sign in' })).toBeVisible()
  expect(await hasSavedSession(page)).toBe(false)
  expect(requests).toEqual([])
  await proof.attach('session-expiry-requests', {
    body: JSON.stringify({ requests, removedOnExpiry: true }),
    contentType: 'application/json',
  })
})

test('signing out cancels a pending sign-in', async ({ page }) => {
  await signInAdmin(page)
  await page.goBack()
  await expect(page).toHaveURL(/\/login$/)
  const form = page.getByRole('main')
  const submit = form.getByRole('button', { name: 'Sign in' })
  await form.getByLabel('Email').fill('bob@email.com')
  await form.getByLabel('Password').fill(process.env.BOB_PASSWORD!)
  let releaseLogin!: () => void
  const waiting = new Promise<void>(resolve => { releaseLogin = resolve })
  await page.route('**/api/auth/login', async route => {
    await waiting
    await route.continue()
  }, { times: 1 })

  try {
    const submitted = page.waitForRequest(request => new URL(request.url()).pathname === '/api/auth/login')
    await submit.click()
    await submitted
    await page.getByRole('button', { name: 'Sign out' }).click()
    releaseLogin()
    await expect(submit).toBeEnabled()
    await expect(page.getByRole('button', { name: 'Sign out' })).toHaveCount(0)
    expect(await hasSavedSession(page)).toBe(false)
    await page.reload()
    await expect(submit).toBeVisible()
  } finally {
    releaseLogin()
  }
})
