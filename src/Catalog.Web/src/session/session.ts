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

interface SessionTicket {
  token: string
  expiresAt: number
}

interface LoginSession extends SessionTicket {
  generation: number
  controller: AbortController
}

const storageKey = 'catalog-session'

function storeTicket(ticket?: SessionTicket) {
  try {
    if (ticket) sessionStorage.setItem(storageKey, JSON.stringify(ticket))
    else sessionStorage.removeItem(storageKey)
  } catch {
    // Browser policy can disable storage while the in-memory session still works.
  }
}

function restoreTicket(): SessionTicket | undefined {
  try {
    const serialized = sessionStorage.getItem(storageKey)
    if (!serialized) return
    const ticket: Partial<SessionTicket> | null = JSON.parse(serialized)
    if (ticket && typeof ticket.token === 'string' && ticket.token &&
      typeof ticket.expiresAt === 'number' && Number.isFinite(ticket.expiresAt) && ticket.expiresAt > Date.now()) {
      return { token: ticket.token, expiresAt: ticket.expiresAt }
    }
  } catch {
    // Malformed saved data is discarded along with expired tickets.
  }
  storeTicket()
}

export function createSession() {
  const current = shallowRef<LoginSession>()
  const access = shallowRef<{ status: 'idle' | 'checking' | 'failed'; account?: Account }>({ status: 'idle' })
  let generation = 0
  let expires: ReturnType<typeof setTimeout> | undefined
  let loginLifetime = new AbortController()
  let accountCheck: { session: LoginSession; promise: Promise<void> } | undefined

  function clear() {
    const previous = current.value
    current.value = undefined
    access.value = { status: 'idle' }
    accountCheck = undefined
    clearTimeout(expires)
    storeTicket()
    previous?.controller.abort()
  }

  function activate(ticket: SessionTicket) {
    const session: LoginSession = { ...ticket, generation: ++generation, controller: new AbortController() }
    expires = setTimeout(clear, ticket.expiresAt - Date.now())
    current.value = session
  }

  function activeSession() {
    if (current.value && current.value.expiresAt <= Date.now()) clear()
    return current.value
  }

  function signOut() {
    loginLifetime.abort()
    loginLifetime = new AbortController()
    clear()
  }

  async function signIn(email: string, password: string, signal: AbortSignal) {
    const startedAt = Date.now()
    const loginSignal = AbortSignal.any([signal, loginLifetime.signal])
    const login = await request<LoginResponse>('/api/auth/login', { ...json('POST', { email, password }), signal: loginSignal })
    loginSignal.throwIfAborted()
    clear()
    const ticket = { token: login.accessToken, expiresAt: startedAt + login.expiresIn * 1000 }
    storeTicket(ticket)
    activate(ticket)
    return login.role
  }

  async function register(email: string, password: string, signal: AbortSignal) {
    await request<Account>('/api/auth/register', { ...json('POST', { email, password }), signal })
  }

  function ensureCurrent() {
    const session = activeSession()
    if (!session) return Promise.resolve()
    if (accountCheck?.session === session) return accountCheck.promise

    const promise = request<Account>('/api/auth/me', { signal: session.controller.signal }, session.token)
      .then(account => {
        if (activeSession() !== session) return
        const previous = access.value.account
        if (previous && (account.id !== previous.id || account.role !== previous.role)) clear()
        else access.value = { status: 'idle', account }
      })
      .catch((error: unknown) => {
        if (current.value !== session) return
        if (error instanceof RequestError && (error.status === 401 || error.status === 403)) {
          clear()
        } else {
          access.value = { status: 'failed', account: access.value.account }
        }
      })
      .finally(() => {
        if (accountCheck?.session === session) accountCheck = undefined
      })
    accountCheck = { session, promise }
    access.value = { status: 'checking', account: access.value.account }
    return promise
  }

  async function protectedRequest<T>(path: string, options: RequestInit = {}) {
    const session = activeSession()
    if (!session) throw new RequestError(401)
    const signal = options.signal
      ? AbortSignal.any([options.signal, session.controller.signal])
      : session.controller.signal
    try {
      const result = await request<T>(path, { ...options, signal }, session.token)
      activeSession()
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

  const ticket = restoreTicket()
  if (ticket) activate(ticket)

  return {
    current: readonly(current),
    access: readonly(access),
    clear,
    signOut,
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
