import { expect, test } from '@playwright/test'
import { business, cards, catalogResponse, marketing, openCategories, product, requestPath } from './flows'

test('a narrow published storefront stages branch filters and revalidates product details', async ({ page }, proof) => {
  await page.setViewportSize({ width: 390, height: 844 })
  const before = page.waitForResponse(catalogResponse)
  const document = await page.goto('/')
  expect(document?.status()).toBe(200)
  expect((await before).status()).toBe(200)
  await expect(page.getByText('11 products', { exact: true })).toBeVisible()

  const categories = page.getByRole('button', { name: 'Categories' })
  await categories.focus()
  await categories.press('Enter')
  const filter = page.getByRole('dialog', { name: 'Filter categories' })
  await expect(filter.getByRole('checkbox', { name: 'Print Products' })).toBeFocused()
  await filter.getByRole('button', { name: 'Expand Business', exact: true }).click()
  await filter.getByRole('checkbox', { name: 'Business', exact: true }).check()
  await expect(filter.getByRole('checkbox', { name: business, exact: true })).toBeChecked()
  await expect(filter.getByRole('checkbox', { name: marketing, exact: true })).toBeChecked()
  await filter.getByRole('checkbox', { name: marketing, exact: true }).uncheck()
  await expect(filter.getByRole('checkbox', { name: 'Business', exact: true })).toBeChecked({ indeterminate: true })
  await filter.getByRole('button', { name: 'Expand Publishing & Custom' }).click()
  await filter.getByRole('checkbox', { name: 'Specialty & Custom' }).check()
  await expect(page.getByText('11 products', { exact: true })).toBeVisible()
  expect(new URL(page.url()).search).toBe('')

  const bounds = await filter.boundingBox()
  expect(bounds).not.toBeNull()
  expect(bounds!.x).toBeGreaterThanOrEqual(0)
  expect(bounds!.x + bounds!.width).toBeLessThanOrEqual(390)
  const filtered = page.waitForResponse(response =>
    catalogResponse(response) && new URL(response.url()).searchParams.getAll('categoryId').length === 2,
  )
  await filter.getByRole('button', { name: 'Apply' }).click()
  const filteredResponse = await filtered
  expect(filteredResponse.status()).toBe(200)
  await expect(categories).toBeFocused()
  await expect(page.getByText('5 products', { exact: true })).toBeVisible()
  await expect(product(page, 'Flyers')).toHaveCount(0)

  const prior = page.url()
  const draft = await openCategories(page)
  await draft.getByRole('button', { name: 'Clear' }).click()
  await page.keyboard.press('Escape')
  await expect(draft).toBeHidden()
  await expect(categories).toBeFocused()
  expect(page.url()).toBe(prior)
  await expect(page.getByText('5 products', { exact: true })).toBeVisible()

  const historyDraft = await openCategories(page)
  await historyDraft.getByRole('button', { name: 'Clear' }).click()
  await page.goBack()
  await expect(historyDraft).toBeHidden()
  await expect(page.getByText('11 products', { exact: true })).toBeVisible()
  await page.goForward()
  await expect(page.getByText('5 products', { exact: true })).toBeVisible()

  const detailsRequest = page.waitForResponse(response => requestPath(response.url()) === requestPath(filteredResponse.url()))
  await product(page).press('Enter')
  const detailsResponse = await detailsRequest
  expect(detailsResponse.status()).toBe(200)
  const details = page.getByRole('dialog', { name: cards })
  await expect(details).toBeVisible()
  await expect(details.getByText('Business cards in matte, gloss, or soft-touch finish.')).toBeVisible()
  await expect(details.getByText('Print Products / Business / Business Essentials')).toBeVisible()
  await expect(details.getByText('$15 - $100')).toBeVisible()
  const overflow = await page.locator('html').evaluate(element => element.scrollWidth > window.innerWidth)
  expect(overflow).toBe(false)
  await proof.attach('storefront-mobile', {
    body: await page.screenshot({ animations: 'disabled' }),
    contentType: 'image/png',
  })
  await page.keyboard.press('Escape')
  await expect(product(page)).toBeFocused()

  await proof.attach('catalog-requests', {
    body: JSON.stringify([
      { request: '/', status: document?.status() },
      { request: requestPath(filteredResponse.url()), status: filteredResponse.status(), renderedProducts: 5 },
      { request: requestPath(detailsResponse.url()), status: detailsResponse.status(), openedProduct: cards },
    ], null, 2),
    contentType: 'application/json',
  })
})
