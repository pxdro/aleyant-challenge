import { defineConfig, devices } from '@playwright/test'

export default defineConfig({
  testDir: './tests',
  timeout: 45_000,
  expect: { timeout: 8_000 },
  workers: 1,
  reporter: 'line',
  use: {
    ...devices['Desktop Chrome'],
    baseURL: process.env.CATALOG_BASE_URL ?? 'http://127.0.0.1:8080',
    trace: 'off',
    video: 'off',
    screenshot: 'off',
  },
})
