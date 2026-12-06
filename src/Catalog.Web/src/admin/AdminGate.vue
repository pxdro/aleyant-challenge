<script setup lang="ts">
import { onMounted, onScopeDispose, ref, watch } from 'vue'
import { RouterLink, useRouter } from 'vue-router'
import { useSession, type Account } from '../session/session'
import AdminDashboard from './AdminDashboard.vue'

const session = useSession()
const router = useRouter()
const account = ref<Account>()
const status = ref<'checking' | 'anonymous' | 'denied' | 'failed' | 'allowed'>('checking')
let requestGeneration = 0

async function checkAccess() {
  const generation = ++requestGeneration
  const authenticated = session.current.value
  if (!authenticated) {
    status.value = 'anonymous'
    account.value = undefined
    return
  }

  if (status.value !== 'allowed') status.value = 'checking'
  try {
    const identity = await session.ensureCurrent()
    if (generation !== requestGeneration || authenticated !== session.current.value) return
    account.value = identity
    status.value = identity?.role === 'Admin' ? 'allowed' : identity ? 'denied' : 'anonymous'
  } catch {
    if (generation === requestGeneration) {
      account.value = undefined
      status.value = 'failed'
    }
  }
}

watch(session.current, (current, previous) => {
  account.value = undefined
  if (!current && previous) void router.replace('/login')
  else void checkAccess()
}, { flush: 'sync' })

onMounted(() => {
  void checkAccess()
  window.addEventListener('focus', checkAccess)
})

onScopeDispose(() => {
  requestGeneration += 1
  window.removeEventListener('focus', checkAccess)
})
</script>

<template>
  <AdminDashboard v-if="status === 'allowed' && account && session.current.value" :key="session.current.value.generation" :account="account" />
  <section v-else class="site-width admin-shell">
    <h1>Catalog administration</h1>
    <div v-if="status === 'checking'" class="screen-state" role="status">Checking access…</div>
    <div v-else-if="status === 'anonymous'" class="screen-state">
      <p>Sign in with an administrator account to manage the catalog.</p>
      <RouterLink class="button button-primary" to="/login">Go to sign in</RouterLink>
    </div>
    <div v-else-if="status === 'denied'" class="screen-state">
      <p>Only administrators can access this page.</p>
      <RouterLink class="button button-outline" to="/">Back to catalog</RouterLink>
    </div>
    <div v-else class="screen-state" role="alert">
      <p>Administrator access could not be verified.</p>
      <button class="button button-primary" type="button" @click="checkAccess">Retry</button>
    </div>
  </section>
</template>
