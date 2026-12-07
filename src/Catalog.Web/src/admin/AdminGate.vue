<script setup lang="ts">
import { computed, onMounted, onScopeDispose, watch } from 'vue'
import { RouterLink, useRouter } from 'vue-router'
import { useSession } from '../session/session'
import AdminDashboard from './AdminDashboard.vue'

const session = useSession()
const router = useRouter()
const account = computed(() => session.access.value.account)
const status = computed(() => {
  if (!session.current.value) return 'anonymous'
  const access = session.access.value
  if (access.status === 'failed') return 'failed'
  if (access.status === 'checking' || !access.account) return 'checking'
  return access.account.role === 'Admin' ? 'allowed' : 'denied'
})
const checkAccess = () => { void session.ensureCurrent() }

watch(session.current, (current, previous) => {
  if (!current && previous) void router.replace('/login')
  else if (current) checkAccess()
}, { immediate: true, flush: 'sync' })

onMounted(() => {
  window.addEventListener('focus', checkAccess)
})

onScopeDispose(() => {
  window.removeEventListener('focus', checkAccess)
})
</script>

<template>
  <AdminDashboard
    v-if="account?.role === 'Admin' && session.current.value"
    :key="session.current.value.generation"
    :account="account"
    :available="status === 'allowed'"
  />
  <section v-if="status !== 'allowed'" class="site-width admin-shell">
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
