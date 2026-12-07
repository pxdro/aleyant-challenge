import type { Category } from '../catalog/catalog'

export interface CategoryNode extends Category {
  children: CategoryNode[]
}

export function categoryTree(categories: readonly Category[]) {
  const nodes = new Map(categories.map(category => [category.id, { ...category, children: [] } as CategoryNode]))
  const roots: CategoryNode[] = []
  for (const node of nodes.values()) {
    const parent = node.parentId ? nodes.get(node.parentId) : undefined
    if (parent) parent.children.push(node)
    else roots.push(node)
  }
  return { nodes, roots }
}

export function selectionStatus(id: string, selected: ReadonlySet<string>, nodes: ReadonlyMap<string, CategoryNode>) {
  if (coveringBranch(id, selected, nodes)) return 'checked'
  for (const branch of selected) {
    if (isDescendant(branch, id, nodes)) return 'mixed'
  }
  return 'unchecked'
}

function coveringBranch(id: string, selected: ReadonlySet<string>, nodes: ReadonlyMap<string, CategoryNode>) {
  let branch: string | undefined
  for (let current: string | undefined = id; current; current = nodes.get(current)?.parentId) {
    if (selected.has(current)) branch = current
  }
  return branch
}

function isDescendant(id: string, ancestor: string, nodes: ReadonlyMap<string, CategoryNode>) {
  for (let current = nodes.get(id)?.parentId; current; current = nodes.get(current)?.parentId) {
    if (current === ancestor) return true
  }
  return false
}

export function toggleBranch(id: string, selected: ReadonlySet<string>, nodes: ReadonlyMap<string, CategoryNode>) {
  const result = new Set(selected)
  const branch = coveringBranch(id, selected, nodes)
  for (const current of selected) {
    if (current === id || isDescendant(current, id, nodes)) result.delete(current)
  }
  if (!branch) {
    result.add(id)
    return result
  }

  // A live move can leave several explicitly selected ancestors on this path.
  for (let child = id; child !== branch;) {
    const parentId = nodes.get(child)?.parentId
    const parent = parentId ? nodes.get(parentId) : undefined
    if (!parent) break
    result.delete(parent.id)
    for (const sibling of parent.children) {
      if (sibling.id !== child) result.add(sibling.id)
    }
    child = parent.id
  }
  return result
}
