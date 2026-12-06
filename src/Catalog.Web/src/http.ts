export class RequestError extends Error {
  constructor(readonly status: number, readonly code?: string, readonly fields?: Record<string, string[]>) {
    super(`Request failed (${status})`)
  }
}

export async function request<T>(path: string, options: RequestInit = {}, token?: string): Promise<T> {
  const headers = new Headers(options.headers)
  if (options.body) headers.set('Content-Type', 'application/json')
  if (token) headers.set('Authorization', `Bearer ${token}`)
  const response = await fetch(path, { ...options, headers, cache: 'no-store', redirect: 'error' })

  if (!response.ok) {
    let problem: { code?: string; errors?: Record<string, string[]> } | undefined
    if (response.headers.get('content-type')?.includes('json')) {
      try {
        problem = await response.json()
      } catch (error) {
        if (options.signal?.aborted) throw error
      }
    }
    const correlation = response.headers.get('x-correlation-id') ?? response.headers.get('traceparent')
    if (correlation) console.warn('Request failed', response.status, correlation)
    throw new RequestError(response.status, problem?.code, problem?.errors)
  }

  if (response.status === 204) return undefined as T
  return response.json()
}

export function json(method: 'POST' | 'PUT', body: object): RequestInit {
  return { method, body: JSON.stringify(body) }
}
