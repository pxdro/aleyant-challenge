import { expect, type Page, type Response } from '@playwright/test'

export const business = 'Business Essentials'
export const marketing = 'Marketing Materials'
export const cards = 'Business Cards'

export async function signIn(page: Page, email = 'bob@email.com', suppliedPassword?: string) {
  const password = suppliedPassword ?? process.env.BOB_PASSWORD
  if (!password) throw new Error('Set BOB_PASSWORD to the password of the isolated proof package.')
  await page.goto('/login')
  const form = page.getByRole('main')
  await form.getByLabel('Email').fill(email)
  await form.getByLabel('Password').fill(password)
  await form.getByRole('button', { name: 'Sign in' }).click()
}

export async function signInAdmin(page: Page) {
  await signIn(page)
  await expect(page.getByRole('list', { name: 'Products' })).toBeVisible()
  await expect(page.getByRole('list', { name: 'Users' })).toBeVisible()
}

export function catalogResponse(response: Response) {
  return new URL(response.url()).pathname === '/api/catalog' && response.request().method() === 'GET'
}

export async function openCategories(page: Page) {
  await page.getByRole('button', { name: 'Categories' }).click()
  return page.getByRole('dialog', { name: 'Filter categories' })
}

export async function applyCategory(page: Page, category: string) {
  const dialog = await openCategories(page)
  const clear = dialog.getByRole('button', { name: 'Clear' })
  if (await clear.isEnabled()) await clear.click()
  await dialog.getByRole('button', { name: 'Expand Business', exact: true }).click()
  await dialog.getByRole('checkbox', { name: category, exact: true }).check()
  await dialog.getByRole('button', { name: 'Apply' }).click()
}

export function product(page: Page, name = cards) {
  return page.getByRole('button', { name: `View ${name}`, exact: true })
}

export async function moveCards(admin: Page, category: string, onCommit?: () => void) {
  await admin.getByRole('button', { name: 'Move product Business Cards' }).click()
  const dialog = admin.getByRole('dialog', { name: 'Move product' })
  await dialog.getByLabel('Destination category').selectOption({ label: `Print Products / Business / ${category}` })
  const result = admin.waitForResponse(response =>
    response.request().method() === 'PUT' && /\/api\/products\/[^/]+\/category$/.test(new URL(response.url()).pathname),
  )
  await dialog.getByRole('button', { name: 'Save' }).click()
  const response = await result
  expect(response.status()).toBe(204)
  onCommit?.()
  await expect(dialog).toBeHidden()
  await expect(admin.getByRole('listitem').filter({ hasText: 'Business Cards' })).toContainText(category)
  return response
}

export async function restoreCards(admin: Page) {
  await signInAdmin(admin)
  await moveCards(admin, business)
}

export function requestPath(url: string) {
  const value = new URL(url)
  return value.pathname + value.search
}
