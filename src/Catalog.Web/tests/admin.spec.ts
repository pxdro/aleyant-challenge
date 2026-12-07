import { randomUUID } from 'node:crypto'
import { expect, test, type Locator, type Page } from '@playwright/test'
import { business, cards, catalogResponse, marketing, openCategories, product, requestPath, signIn, signInAdmin } from './flows'

interface Evidence {
  method: string
  path: string
  status: number
  code?: string
}

async function submit(
  page: Page,
  dialog: Locator,
  method: 'POST' | 'PUT' | 'DELETE',
  path: RegExp,
  evidence: Evidence[],
  status = 204,
  onCommit?: () => void,
) {
  const result = page.waitForResponse(response =>
    response.request().method() === method && path.test(new URL(response.url()).pathname),
  )
  await dialog.getByRole('button', { name: method === 'DELETE' ? 'Delete' : 'Save', exact: true }).click()
  const response = await result
  expect(response.status()).toBe(status)
  if (status < 400) onCommit?.()
  const problem: { code?: string } | undefined = status >= 400 ? await response.json() : undefined
  evidence.push({ method, path: requestPath(response.url()), status: response.status(), code: problem?.code })
  if (status < 400) await expect(dialog).toBeHidden()
  return response
}

test('the published admin creates, renames, moves, edits and deletes catalog records', async ({ page: admin, browser, baseURL }, proof) => {
  await signInAdmin(admin)
  await admin.setViewportSize({ width: 390, height: 844 })
  const suffix = randomUUID().slice(0, 8)
  const createdCategory = `Proof Category ${suffix}`
  const renamedCategory = `Proof Renamed ${suffix}`
  const productName = `Proof Stock ${suffix}`
  const evidence: Evidence[] = []
  const visitorContext = await browser.newContext({ baseURL })
  const visitor = await visitorContext.newPage()
  let categoryName: string | undefined
  let createdProduct = false

  try {
    await admin.getByRole('button', { name: 'Add category' }).click()
    const createCategory = admin.getByRole('dialog', { name: 'Add category' })
    await createCategory.getByRole('textbox', { name: 'Name', exact: true }).fill(createdCategory)
    await submit(admin, createCategory, 'POST', /^\/api\/categories$/, evidence, 201, () => { categoryName = createdCategory })
    await expect(admin.getByText(createdCategory, { exact: true })).toBeVisible()

    await admin.getByRole('button', { name: `Rename category ${createdCategory}` }).click()
    const rename = admin.getByRole('dialog', { name: 'Rename category' })
    await rename.getByRole('textbox', { name: 'Name', exact: true }).fill(renamedCategory)
    await submit(admin, rename, 'PUT', /\/api\/categories\/[^/]+\/name$/, evidence, 204, () => { categoryName = renamedCategory })
    await expect(admin.getByText(renamedCategory, { exact: true })).toBeVisible()

    await admin.getByRole('button', { name: `Move category ${renamedCategory}` }).click()
    const moveCategory = admin.getByRole('dialog', { name: 'Move category' })
    await moveCategory.getByLabel('Parent category').selectOption({ label: 'Print Products' })
    await submit(admin, moveCategory, 'PUT', /\/api\/categories\/[^/]+\/parent$/, evidence)
    await expect(admin.getByText(`Print Products / ${renamedCategory}`, { exact: true })).toBeVisible()

    await admin.getByRole('button', { name: 'Add product' }).click()
    const createProduct = admin.getByRole('dialog', { name: 'Add product' })
    await createProduct.getByRole('textbox', { name: 'Name', exact: true }).fill(productName)
    await createProduct.getByLabel('Description').fill('A test stock item with no image.')
    await createProduct.getByLabel('Price range').fill('$20 - $30')
    await createProduct.getByLabel('Destination category').selectOption({ label: `Print Products / ${renamedCategory}` })
    await submit(admin, createProduct, 'POST', /^\/api\/products$/, evidence, 201, () => { createdProduct = true })
    await expect(admin.getByText(productName, { exact: true })).toBeVisible()

    await admin.getByRole('button', { name: `Delete category ${renamedCategory}` }).click()
    const occupied = admin.getByRole('dialog', { name: 'Delete category' })
    const occupiedResponse = await submit(admin, occupied, 'DELETE', /\/api\/categories\/[^/]+$/, evidence, 409)
    expect((await occupiedResponse.json()).code).toBe('category_not_empty')
    await expect(occupied.getByRole('alert')).toContainText('Move or remove this category’s products')
    await occupied.getByRole('button', { name: 'Cancel' }).click()

    await admin.getByRole('button', { name: `Edit product ${productName}` }).click()
    const edit = admin.getByRole('dialog', { name: 'Edit product details' })
    await edit.getByLabel('Description').fill('Updated test description.')
    await edit.getByLabel('Price range').fill('$25 - $35')
    await submit(admin, edit, 'PUT', /\/api\/products\/[^/]+\/details$/, evidence)

    await admin.getByRole('button', { name: `Move product ${productName}` }).click()
    const moveProduct = admin.getByRole('dialog', { name: 'Move product' })
    await moveProduct.getByLabel('Destination category').selectOption({ label: 'Print Products / Business' })
    await submit(admin, moveProduct, 'PUT', /\/api\/products\/[^/]+\/category$/, evidence)

    await visitor.goto('/')
    await expect(product(visitor, productName)).toBeVisible()
    const filter = await openCategories(visitor)
    await filter.getByRole('button', { name: 'Expand Business', exact: true }).click()
    await filter.getByRole('checkbox', { name: business, exact: true }).check()
    await filter.getByRole('checkbox', { name: marketing, exact: true }).check()
    await expect(filter.getByRole('checkbox', { name: 'Business', exact: true })).toBeChecked({ indeterminate: true })
    await filter.getByRole('button', { name: 'Apply' }).click()
    await expect(visitor.getByText('6 products', { exact: true })).toBeVisible()
    await expect(product(visitor, productName)).toHaveCount(0)

    const explicit = await openCategories(visitor)
    await explicit.getByRole('checkbox', { name: 'Business', exact: true }).check()
    await explicit.getByRole('button', { name: 'Apply' }).click()
    await expect(visitor.getByText('7 products', { exact: true })).toBeVisible()
    expect(new URL(visitor.url()).searchParams.getAll('categoryId')).toHaveLength(1)
    await product(visitor, productName).click()
    const details = visitor.getByRole('dialog', { name: productName })
    await expect(details.getByText('Updated test description.')).toBeVisible()
    await expect(details.getByText('$25 - $35')).toBeVisible()
    await visitor.keyboard.press('Escape')

    const selectDeleted = await openCategories(visitor)
    await selectDeleted.getByRole('button', { name: 'Clear' }).click()
    await selectDeleted.getByRole('checkbox', { name: renamedCategory, exact: true }).check()
    await selectDeleted.getByRole('button', { name: 'Apply' }).click()
    await expect(visitor.getByText('No products match these categories.')).toBeVisible()
    const savedFilter = visitor.url()

    await admin.getByRole('button', { name: `Delete category ${renamedCategory}` }).click()
    await submit(admin, admin.getByRole('dialog', { name: 'Delete category' }), 'DELETE',
      /\/api\/categories\/[^/]+$/, evidence, 204, () => { categoryName = undefined })
    await expect(visitor.getByText('Unavailable category', { exact: true })).toBeVisible()
    expect(visitor.url()).toBe(savedFilter)
    await expect(visitor.getByText('No products match these categories.')).toBeVisible()
    const removeUnavailable = await openCategories(visitor)
    await removeUnavailable.getByRole('button', { name: 'Remove unavailable' }).click()
    expect(visitor.url()).toBe(savedFilter)
    await removeUnavailable.getByRole('button', { name: 'Apply' }).click()
    await expect(visitor.getByText('12 products', { exact: true })).toBeVisible()

    const overflow = await admin.locator('html').evaluate(element => element.scrollWidth > window.innerWidth)
    expect(overflow).toBe(false)
  } finally {
    if (createdProduct || categoryName) await signInAdmin(admin)
    if (createdProduct) {
      await admin.getByRole('button', { name: `Delete product ${productName}` }).click()
      await submit(admin, admin.getByRole('dialog', { name: 'Delete product' }), 'DELETE', /\/api\/products\/[^/]+$/, evidence)
    }
    if (categoryName) {
      await admin.getByRole('button', { name: `Delete category ${categoryName}` }).click()
      await submit(admin, admin.getByRole('dialog', { name: 'Delete category' }), 'DELETE', /\/api\/categories\/[^/]+$/, evidence)
    }
    await visitorContext.close()
    await proof.attach('catalog-administration-requests', { body: JSON.stringify(evidence, null, 2), contentType: 'application/json' })
  }
})

test('one uncheck excludes a selected branch that moved under another applied branch', async ({ page: admin, browser, baseURL }, proof) => {
  const suffix = randomUUID().slice(0, 8)
  const categoryName = `Proof Reparent ${suffix}`
  const productName = `Proof Reparent Product ${suffix}`
  const evidence: Evidence[] = []
  const visitorContext = await browser.newContext({ baseURL })
  const visitor = await visitorContext.newPage()
  let createdCategory = false
  let createdProduct = false

  try {
    await signInAdmin(admin)
    await admin.getByRole('button', { name: 'Add category' }).click()
    const createCategory = admin.getByRole('dialog', { name: 'Add category' })
    await createCategory.getByRole('textbox', { name: 'Name', exact: true }).fill(categoryName)
    await submit(admin, createCategory, 'POST', /^\/api\/categories$/, evidence, 201, () => { createdCategory = true })

    await admin.getByRole('button', { name: 'Add product' }).click()
    const createProduct = admin.getByRole('dialog', { name: 'Add product' })
    await createProduct.getByRole('textbox', { name: 'Name', exact: true }).fill(productName)
    await createProduct.getByLabel('Description').fill('Test product for live category moves.')
    await createProduct.getByLabel('Price range').fill('$20 - $30')
    await createProduct.getByLabel('Destination category').selectOption({ label: categoryName })
    await submit(admin, createProduct, 'POST', /^\/api\/products$/, evidence, 201, () => { createdProduct = true })

    await visitor.goto('/')
    await expect(product(visitor, productName)).toBeVisible()
    const initial = await openCategories(visitor)
    await initial.getByRole('checkbox', { name: 'Business', exact: true }).check()
    await initial.getByRole('checkbox', { name: categoryName, exact: true }).check()
    const appliedRead = visitor.waitForResponse(response => catalogResponse(response) &&
      new URL(response.url()).searchParams.getAll('categoryId').length === 2)
    await initial.getByRole('button', { name: 'Apply' }).click()
    await appliedRead
    const appliedUrl = visitor.url()
    const appliedSearch = new URL(appliedUrl).search

    await admin.getByRole('button', { name: `Move category ${categoryName}` }).click()
    const move = admin.getByRole('dialog', { name: 'Move category' })
    await move.getByLabel('Parent category').selectOption({ label: 'Print Products / Business' })
    const refreshed = visitor.waitForResponse(response =>
      catalogResponse(response) && new URL(response.url()).search === appliedSearch,
    )
    await submit(admin, move, 'PUT', /\/api\/categories\/[^/]+\/parent$/, evidence)
    expect((await refreshed).status()).toBe(200)
    expect(visitor.url()).toBe(appliedUrl)

    const moved = await openCategories(visitor)
    const movedBranch = moved.getByRole('checkbox', { name: categoryName, exact: true })
    await expect(movedBranch).toBeHidden()
    await moved.getByRole('button', { name: 'Expand Business', exact: true }).click()
    await movedBranch.uncheck()
    const result = visitor.waitForResponse(response =>
      catalogResponse(response) && new URL(response.url()).search !== appliedSearch,
    )
    await moved.getByRole('button', { name: 'Apply' }).click()
    const filtered = await result
    evidence.push({ method: 'GET', path: requestPath(filtered.url()), status: filtered.status() })
    await expect(product(visitor, productName)).toHaveCount(0)
    await expect(product(visitor, cards)).toBeVisible()
    const reopened = await openCategories(visitor)
    await reopened.getByRole('button', { name: 'Expand Business', exact: true }).click()
    await expect(reopened.getByRole('checkbox', { name: categoryName, exact: true })).not.toBeChecked()
  } finally {
    if (createdProduct || createdCategory) await signInAdmin(admin)
    if (createdProduct) {
      await admin.getByRole('button', { name: `Delete product ${productName}` }).click()
      await submit(admin, admin.getByRole('dialog', { name: 'Delete product' }), 'DELETE', /\/api\/products\/[^/]+$/, evidence)
    }
    if (createdCategory) {
      await admin.getByRole('button', { name: `Delete category ${categoryName}` }).click()
      await submit(admin, admin.getByRole('dialog', { name: 'Delete category' }), 'DELETE', /\/api\/categories\/[^/]+$/, evidence)
    }
    await visitorContext.close()
    await proof.attach('reparented-branch-requests', { body: JSON.stringify(evidence, null, 2), contentType: 'application/json' })
  }
})

test('an uncertain create keeps its draft and replay identifier after an access check fails', async ({ page: admin }, proof) => {
  const productName = `Proof Retry ${randomUUID().slice(0, 8)}`
  const evidence: Evidence[] = []
  const attempts: { requestId: string; status: number }[] = []

  try {
    await signInAdmin(admin)
    await admin.route('**/api/products', async route => {
      const { requestId } = route.request().postDataJSON() as { requestId: string }
      const response = await route.fetch()
      attempts.push({ requestId, status: response.status() })
      if (attempts.length === 1) await route.abort()
      else await route.fulfill({ response })
    })
    await admin.getByRole('button', { name: 'Add product' }).click()
    const form = admin.getByRole('dialog', { name: 'Add product' })
    const name = form.getByRole('textbox', { name: 'Name', exact: true })
    const description = form.getByLabel('Description')
    const price = form.getByLabel('Price range')
    const destination = form.getByLabel('Destination category')
    await name.fill(productName)
    await description.fill('Test product for an ambiguous creation response.')
    await price.fill('$20 - $30')
    await destination.selectOption({ label: 'Print Products / Business / Business Essentials' })
    const categoryId = await destination.inputValue()
    await form.getByRole('button', { name: 'Save' }).click()
    await expect(form.getByRole('alert')).toContainText('The create result could not be confirmed')
    expect(attempts.map(attempt => attempt.status)).toEqual([201])

    await admin.route('**/api/auth/me', route => route.fulfill({ status: 503 }), { times: 1 })
    const accessFailure = admin.waitForResponse(response => new URL(response.url()).pathname === '/api/auth/me')
    await admin.evaluate(() => window.dispatchEvent(new Event('focus')))
    expect((await accessFailure).status()).toBe(503)
    evidence.push({ method: 'GET', path: '/api/auth/me', status: 503 })
    const accessError = admin.getByRole('alert').filter({ hasText: 'Administrator access could not be verified' })
    await expect(accessError).toBeVisible()
    await expect(form).toBeHidden()
    await expect(admin.getByRole('list', { name: 'Users' })).toBeHidden()
    const accessRecovered = admin.waitForResponse(response => new URL(response.url()).pathname === '/api/auth/me')
    await accessError.getByRole('button', { name: 'Retry' }).click()
    expect((await accessRecovered).status()).toBe(200)
    evidence.push({ method: 'GET', path: '/api/auth/me', status: 200 })

    await expect(form).toBeVisible()
    await expect(name).toHaveValue(productName)
    await expect(description).toHaveValue('Test product for an ambiguous creation response.')
    await expect(price).toHaveValue('$20 - $30')
    await expect(destination).toHaveValue(categoryId)
    await submit(admin, form, 'POST', /^\/api\/products$/, evidence)
    expect(attempts.map(attempt => attempt.status)).toEqual([201, 204])
    expect(attempts[0].requestId).toBeTruthy()
    expect(attempts[1].requestId).toBe(attempts[0].requestId)
    await expect(admin.getByRole('button', { name: `Delete product ${productName}` })).toHaveCount(1)
  } finally {
    if (attempts.some(attempt => attempt.status === 201)) {
      await signInAdmin(admin)
      const rows = admin.getByRole('button', { name: `Delete product ${productName}`, exact: true })
      for (let remaining = await rows.count(); remaining > 0; remaining -= 1) {
        await rows.first().click()
        await submit(admin, admin.getByRole('dialog', { name: 'Delete product' }), 'DELETE', /\/api\/products\/[^/]+$/, evidence)
        await expect(rows).toHaveCount(remaining - 1)
      }
    }
    await proof.attach('create-replay-requests', { body: JSON.stringify({ attempts, evidence }, null, 2), contentType: 'application/json' })
  }
})

test('registration and role administration enforce the current account in the browser', async ({ page: user, browser, baseURL }, proof) => {
  const adminContext = await browser.newContext({ baseURL })
  const admin = await adminContext.newPage()
  await signInAdmin(admin)
  const email = `proof-${randomUUID()}@example.test`
  const password = `Proof1!${randomUUID()}`
  const evidence: Evidence[] = []
  let registered = false

  try {
    const direct = await user.goto('/admin')
    expect(direct?.status()).toBe(200)
    await user.getByRole('link', { name: 'Go to sign in' }).click()
    await user.getByRole('link', { name: 'Create an account' }).click()
    await expect(user).toHaveURL(/\/register$/)
    await user.getByLabel('Email').fill(email)
    await user.getByLabel('Password', { exact: true }).fill(password)
    const register = user.waitForResponse(response =>
      response.request().method() === 'POST' && new URL(response.url()).pathname === '/api/auth/register',
    )
    await user.getByRole('button', { name: 'Create account' }).click()
    const registration = await register
    expect(registration.status()).toBe(201)
    registered = true
    evidence.push({ method: 'POST', path: '/api/auth/register', status: registration.status() })
    await expect(user).toHaveURL(/\/login$/)
    await user.getByLabel('Email').fill(email)
    await user.getByLabel('Password', { exact: true }).fill(password)
    await user.getByRole('main').getByRole('button', { name: 'Sign in' }).click()
    await expect(user.getByRole('heading', { name: /Print for every project/ })).toBeVisible()
    await expect(user.getByRole('link', { name: 'Admin', exact: true })).toHaveCount(0)

    let forbiddenDirectoryReads = 0
    user.on('request', request => {
      if (new URL(request.url()).pathname === '/api/admin/users') forbiddenDirectoryReads += 1
    })
    for (let back = 0; back < 4; back += 1) await user.goBack()
    await expect(user).toHaveURL(/\/admin$/)
    await expect(user.getByText('Only administrators can access this page.')).toBeVisible()
    expect(forbiddenDirectoryReads).toBe(0)

    await signInAdmin(admin)
    await admin.getByRole('button', { name: `Change role for ${email}` }).click()
    const promote = admin.getByRole('dialog', { name: 'Change role' })
    await promote.getByLabel('Role').selectOption('Admin')
    await submit(admin, promote, 'PUT', /\/api\/admin\/users\/[^/]+\/role$/, evidence)

    await signIn(user, email, password)
    await expect(user.getByRole('list', { name: 'Users' })).toBeVisible()
    await expect(user.getByRole('link', { name: 'Admin', exact: true })).toBeVisible()

    await admin.getByRole('button', { name: `Change role for ${email}` }).click()
    const demote = admin.getByRole('dialog', { name: 'Change role' })
    await demote.getByLabel('Role').selectOption('User')
    await submit(admin, demote, 'PUT', /\/api\/admin\/users\/[^/]+\/role$/, evidence)
    const revoked = user.waitForResponse(response => new URL(response.url()).pathname === '/api/auth/me')
    await user.evaluate(() => window.dispatchEvent(new Event('focus')))
    const rejection = await revoked
    expect(rejection.status()).toBe(403)
    evidence.push({ method: 'GET', path: '/api/auth/me', status: rejection.status() })
    await expect(user).toHaveURL(/\/login$/)
    await expect(user.getByRole('list', { name: 'Users' })).toHaveCount(0)

    await admin.getByRole('button', { name: 'Delete user bob@email.com' }).click()
    const lastAdmin = admin.getByRole('dialog', { name: 'Delete user' })
    await submit(admin, lastAdmin, 'DELETE', /\/api\/admin\/users\/[^/]+$/, evidence, 409)
    await expect(lastAdmin.getByRole('alert')).toContainText('Keep at least one administrator')
    await lastAdmin.getByRole('button', { name: 'Cancel' }).click()
  } finally {
    if (registered) {
      await signInAdmin(admin)
      await admin.getByRole('button', { name: `Delete user ${email}` }).click()
      await submit(admin, admin.getByRole('dialog', { name: 'Delete user' }), 'DELETE', /\/api\/admin\/users\/[^/]+$/, evidence)
    }
    await adminContext.close()
    await proof.attach('access-administration-requests', { body: JSON.stringify(evidence, null, 2), contentType: 'application/json' })
  }
})
