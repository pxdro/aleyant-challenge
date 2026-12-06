<script setup lang="ts">
import type { Account } from '../session/session'
import type { UserAction } from './commands'

defineProps<{ users?: Account[]; loading: boolean; failed: boolean; fetching: boolean }>()
const emit = defineEmits<{ action: [action: UserAction]; retry: [] }>()
</script>

<template>
  <section class="admin-panel" aria-labelledby="admin-users">
    <div class="section-heading">
      <h2 id="admin-users" tabindex="-1">Users</h2>
    </div>
    <div v-if="failed" class="screen-state" role="alert">
      <p>The user directory could not be refreshed.</p>
      <button class="button button-outline" type="button" :disabled="fetching" @click="emit('retry')">Retry users</button>
    </div>
    <p v-else-if="loading" class="section-empty" role="status">Loading users…</p>
    <ul v-if="users?.length" class="admin-list" aria-label="Users">
      <li v-for="account in users" :key="account.id">
        <div>
          <strong>{{ account.email }}</strong>
          <p class="muted">{{ account.role }}</p>
        </div>
        <div class="row-actions">
          <button class="text-button" type="button" :aria-label="`Change role for ${account.email}`" @click="emit('action', { kind: 'change-role', account })">Change role</button>
          <button class="text-button text-danger" type="button" :aria-label="`Delete user ${account.email}`" @click="emit('action', { kind: 'delete-user', account })">Delete</button>
        </div>
      </li>
    </ul>
    <p v-else-if="users" class="section-empty">No users to show.</p>
  </section>
</template>
