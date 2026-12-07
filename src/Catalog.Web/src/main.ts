import { createApp } from 'vue'
import { createRouter, createWebHistory } from 'vue-router'
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query'
import PrimeVue from 'primevue/config'
import Aura from '@primeuix/themes/aura'
import App from './App.vue'
import { createSession, sessionKey } from './session/session'
import './styles.css'

const router = createRouter({
  history: createWebHistory(),
  routes: [
    { path: '/', component: () => import('./storefront/StorefrontPage.vue') },
    { path: '/login', component: () => import('./session/AccountPage.vue'), props: { mode: 'login' } },
    { path: '/register', component: () => import('./session/AccountPage.vue'), props: { mode: 'register' } },
    { path: '/admin', component: () => import('./admin/AdminGate.vue') },
    { path: '/:pathMatch(.*)*', redirect: '/' },
  ],
  scrollBehavior(to, from, saved) {
    return saved ?? (to.path === from.path ? undefined : { top: 0 })
  },
})

const session = createSession()

createApp(App)
  .provide(sessionKey, session)
  .use(router)
  .use(VueQueryPlugin, {
    queryClient: new QueryClient({
      defaultOptions: { queries: { retry: false, refetchOnWindowFocus: false, refetchOnReconnect: false, gcTime: 60_000 } },
    }),
  })
  .use(PrimeVue, { theme: { preset: Aura, options: { darkModeSelector: false } } })
  .mount('#app')

void router.isReady().then(() => {
  if (router.currentRoute.value.path !== '/admin') void session.ensureCurrent()
})
