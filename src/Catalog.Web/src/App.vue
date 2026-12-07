<script setup lang="ts">
import { RouterLink, RouterView, useRouter } from 'vue-router'
import { useSession } from './session/session'

const session = useSession()
const router = useRouter()

function signOut() {
  session.signOut()
  if (router.currentRoute.value.path === '/admin') void router.replace('/')
}
</script>

<template>
  <a class="skip-link" href="#main-content">Skip to content</a>
  <header class="site-header">
    <div class="site-width header-inner">
      <RouterLink class="brand" to="/">
        <span class="brand-mark" aria-hidden="true">i<span>.</span></span>
        Ink &amp; Paper
      </RouterLink>
      <nav aria-label="Main navigation">
        <RouterLink to="/">Catalog</RouterLink>
        <RouterLink v-if="session.access.value.account?.role === 'Admin'" to="/admin">Admin</RouterLink>
        <button v-if="session.current.value" class="button button-outline" type="button" @click="signOut">Sign out</button>
        <RouterLink v-else class="button button-outline" to="/login">Sign in</RouterLink>
      </nav>
    </div>
  </header>
  <main id="main-content" tabindex="-1">
    <RouterView />
  </main>
</template>
