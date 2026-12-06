import { inject, readonly, shallowRef, type InjectionKey } from 'vue'
import { json, request, RequestError } from '../http'

export type Role = 'User' | 'Admin'

export interface Account {
  id: string
  email: string
  role: Role
}

interface LoginResponse {
  tokenType: 'Bearer'
  accessToken: string
  expiresIn: number
  role: Role
}

interface LoginSession {
  generation: number
  role: Role
  token: string
  controller: AbortController
}

export function createSession() {
  const current = shallowRef<LoginSession>()
  let generation = 0
  let expires: ReturnType<typeof setTimeout> | undefined
  let accountCheck: { session: LoginSession; promise: Promise<Account | undefined> } | undefined

  function clear() {
    const previous = current.value
    current.value = undefined
    accountCheck = undefined
    clearTimeout(expires)
    previous?.controller.abort()
  }

  async function signIn(email: string, password: string, signal: AbortSignal) {
    const login = await request<LoginResponse>('/api/auth/login', { ...json('POST', { email, password }), signal })
    signal.throwIfAborted()
    clear()
    current.value = {
      generation: ++generation,
      role: login.role,
      token: login.accessToken,
      controller: new AbortController(),
    }
    expires = setTimeout(clear, login.expiresIn * 1000)
    return login.role
  }

  async function register(email: string, password: string, signal: AbortSignal) {
    await request<Account>('/api/auth/register', { ...json('POST', { email, password }), signal })
  }

  function ensureCurrent() {
    const session = current.value
    if (!session) return Promise.resolve(undefined)
    if (accountCheck?.session === session) return accountCheck.promise

    const promise = request<Account>('/api/auth/me', { signal: session.controller.signal }, session.token)
      .then(account => {
        if (current.value !== session) return undefined
        if (account.role === session.role) return account
        clear()
      })
      .catch((error: unknown) => {
        if (current.value !== session) return undefined
        if (error instanceof RequestError && (error.status === 401 || error.status === 403)) {
          clear()
          return undefined
        }
        throw error
      })
      .finally(() => {
        if (accountCheck?.session === session) accountCheck = undefined
      })
    accountCheck = { session, promise }
    return promise
  }

  async function protectedRequest<T>(path: string, options: RequestInit = {}) {
    const session = current.value
    if (!session) throw new RequestError(401)
    const signal = options.signal
      ? AbortSignal.any([options.signal, session.controller.signal])
      : session.controller.signal
    try {
      const result = await request<T>(path, { ...options, signal }, session.token)
      signal.throwIfAborted()
      return result
    } catch (error) {
      if (current.value === session && error instanceof RequestError) {
        if (error.status === 401) clear()
        if (error.status === 403) await ensureCurrent()
      }
      throw error
    }
  }

  return {
    current: readonly(current),
    clear,
    signIn,
    register,
    ensureCurrent,
    protectedRequest,
  }
}

export const sessionKey: InjectionKey<ReturnType<typeof createSession>> = Symbol('session')

export function useSession() {
  const session = inject(sessionKey)
  if (!session) throw new Error('The account session is not available.')
  return session
}
