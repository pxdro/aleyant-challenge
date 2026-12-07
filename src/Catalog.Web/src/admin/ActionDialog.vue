<script setup lang="ts">
import { computed, onScopeDispose, ref, watch } from 'vue'
import Dialog from 'primevue/dialog'
import { actionError, actionSubject, actionTitle, initialFields, type Action, type Fields } from './commands'

const props = defineProps<{
  action: Action
  categories: { id: string; label: string }[]
  available: boolean
  save: (action: Action, fields: Fields, intent: (payload: object) => string, signal: AbortSignal) => Promise<void>
}>()
const emit = defineEmits<{ closed: [] }>()
const fields = ref(initialFields(props.action))
const visible = ref(true)
const pending = ref(false)
const errorMessage = ref('')
const controller = new AbortController()
let lastIntent: { payload: string; id: string } | undefined

const kind = computed(() => props.action.kind)
const title = computed(() => actionTitle(props.action))
const subject = computed(() => actionSubject(props.action))
const create = computed(() => kind.value.startsWith('create-'))
const remove = computed(() => kind.value.startsWith('delete-'))
const productDetails = computed(() => kind.value === 'create-product' || kind.value === 'edit-product')
const categoryName = computed(() => kind.value === 'create-category' || kind.value === 'rename-category')
const selectParent = computed(() => kind.value === 'create-category' || kind.value === 'move-category')
const selectCategory = computed(() => kind.value === 'create-product' || kind.value === 'move-product')

function intent(payload: object) {
  const serialized = JSON.stringify(payload)
  if (lastIntent?.payload !== serialized) lastIntent = { payload: serialized, id: crypto.randomUUID() }
  return lastIntent.id
}

function close() {
  if (pending.value || !visible.value) return
  visible.value = false
  if (!props.available) emit('closed')
}

async function submit() {
  if (pending.value) return
  pending.value = true
  errorMessage.value = ''
  try {
    await props.save(props.action, fields.value, intent, controller.signal)
    pending.value = false
    close()
  } catch (error) {
    if (!controller.signal.aborted) errorMessage.value = actionError(error, create.value)
  } finally {
    pending.value = false
  }
}

watch(() => props.available, available => {
  if (!available && !visible.value) emit('closed')
})
onScopeDispose(() => controller.abort())
</script>

<template>
  <Dialog
    v-if="available"
    :visible="visible"
    :header="title"
    :close-on-escape="!pending"
    :closable="!pending"
    :draggable="false"
    :pt="{ root: { class: 'action-dialog' } }"
    modal
    @update:visible="close"
    @after-hide="emit('closed')"
  >
    <form class="stacked-form" @submit.prevent="submit">
      <p v-if="remove" class="delete-summary">Permanently delete <strong>{{ subject }}</strong>?</p>
      <p v-else-if="subject" class="form-subject">{{ subject }}</p>

      <label v-if="categoryName || productDetails">
        Name
        <input v-model="fields.name" required :disabled="pending">
      </label>

      <template v-if="productDetails">
        <label>
          Description
          <textarea v-model="fields.description" required rows="4" :disabled="pending"></textarea>
        </label>
        <label>
          Price range
          <input v-model="fields.priceRange" required :disabled="pending">
        </label>
        <label>
          Image URL (optional)
          <input v-model="fields.imageUrl" type="url" placeholder="https://" :disabled="pending">
        </label>
      </template>

      <div v-if="selectParent" class="form-field">
        <label for="action-parent">Parent category</label>
        <select id="action-parent" v-model="fields.parentId" :disabled="pending">
          <option value="">Top level</option>
          <option v-for="category in categories" :key="category.id" :value="category.id">{{ category.label }}</option>
        </select>
      </div>

      <div v-if="selectCategory" class="form-field">
        <label for="action-category">Destination category</label>
        <select id="action-category" v-model="fields.categoryId" required :disabled="pending">
          <option disabled value="">Select a category</option>
          <option v-for="category in categories" :key="category.id" :value="category.id">{{ category.label }}</option>
        </select>
      </div>

      <div v-if="kind === 'change-role'" class="form-field">
        <label for="action-role">Role</label>
        <select id="action-role" v-model="fields.role" :disabled="pending">
          <option>User</option>
          <option>Admin</option>
        </select>
      </div>

      <div v-if="errorMessage" class="form-error" role="alert">
        <p>{{ errorMessage }}</p>
        <a v-if="create" href="/" target="_blank" rel="noopener">Check the storefront in a new tab</a>
      </div>

      <div class="form-actions">
        <button class="button button-outline" type="button" :disabled="pending" :autofocus="remove" @click="close">Cancel</button>
        <button :class="['button', remove ? 'button-danger' : 'button-primary']" type="submit" :disabled="pending">
          {{ pending ? 'Working…' : remove ? 'Delete' : 'Save' }}
        </button>
      </div>
    </form>
  </Dialog>
</template>
