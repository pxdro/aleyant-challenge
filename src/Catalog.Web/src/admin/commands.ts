import type { Category, Product } from '../catalog/catalog'
import { json, RequestError } from '../http'
import type { Account, Role, useSession } from '../session/session'

export type CatalogAction =
  | { kind: 'create-category' }
  | { kind: 'rename-category' | 'move-category' | 'delete-category'; category: Category }
  | { kind: 'create-product' }
  | { kind: 'edit-product' | 'move-product' | 'delete-product'; product: Product }
export type UserAction = { kind: 'change-role' | 'delete-user'; account: Account }
export type Action = CatalogAction | UserAction

export interface Fields {
  name: string
  description: string
  priceRange: string
  imageUrl: string
  categoryId: string
  parentId: string
  role: Role
}

const titles: Record<Action['kind'], string> = {
  'create-category': 'Add category',
  'rename-category': 'Rename category',
  'move-category': 'Move category',
  'delete-category': 'Delete category',
  'create-product': 'Add product',
  'edit-product': 'Edit product details',
  'move-product': 'Move product',
  'delete-product': 'Delete product',
  'change-role': 'Change role',
  'delete-user': 'Delete user',
}

export function actionTitle(action: Action) {
  return titles[action.kind]
}

export function actionSubject(action: Action) {
  if ('category' in action) return action.category.name
  if ('product' in action) return action.product.name
  if ('account' in action) return action.account.email
}

export function initialFields(action: Action): Fields {
  const category = 'category' in action ? action.category : undefined
  const product = 'product' in action ? action.product : undefined
  return {
    name: category?.name ?? product?.name ?? '',
    description: product?.description ?? '',
    priceRange: product?.priceRange ?? '',
    imageUrl: product?.imageUrl ?? '',
    categoryId: product?.categoryId ?? '',
    parentId: category?.parentId ?? '',
    role: 'account' in action ? action.account.role : 'User',
  }
}

export function isUserAction(action: Action): action is UserAction {
  return action.kind === 'change-role' || action.kind === 'delete-user'
}

export function saveAction(
  request: ReturnType<typeof useSession>['protectedRequest'],
  action: Action,
  fields: Fields,
  intent: (payload: object) => string,
  signal: AbortSignal,
) {
  function send(path: string, options: RequestInit) {
    return request<unknown>(`/api/${path}`, { ...options, signal })
  }

  const name = fields.name.trim()
  const parentId = fields.parentId || null
  const details = {
    name,
    description: fields.description.trim(),
    priceRange: fields.priceRange.trim(),
    imageUrl: fields.imageUrl.trim() || null,
  }
  switch (action.kind) {
    case 'create-category': {
      const payload = { name, parentId }
      return send('categories', json('POST', { ...payload, requestId: intent(payload) }))
    }
    case 'rename-category':
      return send(`categories/${action.category.id}/name`, json('PUT', { name }))
    case 'move-category':
      return send(`categories/${action.category.id}/parent`, json('PUT', { parentId }))
    case 'delete-category':
      return send(`categories/${action.category.id}`, { method: 'DELETE' })
    case 'create-product': {
      const payload = { ...details, categoryId: fields.categoryId }
      return send('products', json('POST', { ...payload, requestId: intent(payload) }))
    }
    case 'edit-product':
      return send(`products/${action.product.id}/details`, json('PUT', details))
    case 'move-product':
      return send(`products/${action.product.id}/category`, json('PUT', { categoryId: fields.categoryId }))
    case 'delete-product':
      return send(`products/${action.product.id}`, { method: 'DELETE' })
    case 'change-role':
      return send(`admin/users/${action.account.id}/role`, json('PUT', { role: fields.role }))
    case 'delete-user':
      return send(`admin/users/${action.account.id}`, { method: 'DELETE' })
  }
}

const errors: Readonly<Record<string, string>> = {
  duplicate_category_name: 'A category already uses this name.',
  category_not_empty: 'Move or remove this category’s products and subcategories before deleting it.',
  category_cycle: 'A category cannot move into itself or one of its subcategories.',
  category_depth_exceeded: 'That move or creation would exceed the maximum of 10 category levels.',
  create_id_conflict: 'This submission conflicts with an earlier creation. Cancel, check the catalog, and start again.',
  catalog_busy: 'The catalog is busy. Your changes are still in this form. Please try again.',
  last_admin: 'Keep at least one administrator before deleting or demoting this account.',
}

export function actionError(error: unknown, creating: boolean) {
  if (error instanceof RequestError) {
    const specific = error.code && Object.hasOwn(errors, error.code) ? errors[error.code] : undefined
    if (specific) return specific
    if (error.status === 400) return 'Check the submitted values and try again.'
    if (error.status === 401 || error.status === 403) return 'Your account cannot perform this action.'
    if (error.status === 404) return 'The item or destination is no longer available. Review the refreshed catalog and try again.'
    if (error.status === 409) return 'This action conflicts with the current data. Review your choices and try again.'
  }
  return creating
    ? 'The create result could not be confirmed. Check the catalog, then retry with the same details to avoid a duplicate.'
    : 'The result could not be confirmed. Review the current data before trying again.'
}
