<script setup lang="ts">
import { onScopeDispose, ref, watch } from 'vue'
import { RouterLink, useRouter } from 'vue-router'
import { RequestError } from '../http'
import { useSession } from './session'

const props = defineProps<{ mode: 'login' | 'register' }>()
const router = useRouter()
const session = useSession()
const email = ref('')
const password = ref('')
const errorMessage = ref('')
const registered = ref(false)
const pending = ref(false)
let controller: AbortController | undefined

function failure(error: unknown) {
  if (error instanceof RequestError) {
    if (error.status === 401) return 'The email or password is incorrect.'
    if (error.code === 'duplicate_email' || error.status === 409) return 'An account already exists for this email.'
    if (error.status === 400) return 'Check your email and the password requirements, then try again.'
    if (error.status === 429) return 'Too many attempts. Wait a moment before trying again.'
  }
  return 'The account service is unavailable. Please try again.'
}

async function submit() {
  if (pending.value) return
  const submission = new AbortController()
  controller = submission
  pending.value = true
  errorMessage.value = ''
  try {
    if (props.mode === 'register') {
      await session.register(email.value.trim(), password.value, submission.signal)
      submission.signal.throwIfAborted()
      registered.value = true
      await router.push('/login')
    } else {
      const role = await session.signIn(email.value.trim(), password.value, submission.signal)
      await router.push(role === 'Admin' ? '/admin' : '/')
    }
  } catch (error) {
    if (!submission.signal.aborted) errorMessage.value = failure(error)
  } finally {
    if (controller === submission) pending.value = false
  }
}

watch(() => props.mode, () => {
  controller?.abort()
  controller = undefined
  pending.value = false
  errorMessage.value = ''
  password.value = ''
  if (props.mode === 'register') registered.value = false
})

onScopeDispose(() => controller?.abort())
</script>

<template>
  <section class="site-width account-section">
    <div class="account-card">
      <h1>{{ mode === 'login' ? 'Sign in' : 'Create an account' }}</h1>
      <p v-if="registered && mode === 'login'" class="inline-notice" role="status">
        Your account was created. You can sign in now.
      </p>
      <form class="stacked-form" @submit.prevent="submit">
        <label>
          Email
          <input v-model="email" type="email" autocomplete="email" required maxlength="254" :disabled="pending">
        </label>
        <label>
          Password
          <input
            v-model="password"
            type="password" maxlength="128"
            :autocomplete="mode === 'login' ? 'current-password' : 'new-password'"
            required
            :aria-describedby="mode === 'register' ? 'password-hint' : undefined"
            :disabled="pending"
          >
        </label>
        <p v-if="mode === 'register'" id="password-hint" class="muted form-hint">
          Use at least 6 characters with an uppercase letter, a lowercase letter, a number, and a symbol.
        </p>
        <p v-if="errorMessage" role="alert" class="form-error">{{ errorMessage }}</p>
        <button class="button button-primary" type="submit" :disabled="pending">
          {{ pending ? 'Please wait…' : mode === 'login' ? 'Sign in' : 'Create account' }}
        </button>
      </form>
      <p class="account-link">
        <RouterLink v-if="mode === 'login'" to="/register">Create an account</RouterLink>
        <RouterLink v-else to="/login">Already registered? Sign in</RouterLink>
      </p>
    </div>
  </section>
</template>
