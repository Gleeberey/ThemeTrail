import process from 'node:process'
import { defineConfig, devices } from '@playwright/test'

const useRealApi = process.env.E2E_REAL_API === '1'

// Default run: dev server in MSW mock mode, no backend needed (works in CI).
const MOCK_PORT = 5173
// Opt-in run (E2E_REAL_API=1): dev server proxying /api to the real API
// (API_PROXY_TARGET, default https://localhost:7025).
const REAL_PORT = 5174

const webServers = [
  {
    command: `npm run dev -- --host 127.0.0.1 --port ${MOCK_PORT} --strictPort`,
    url: `http://127.0.0.1:${MOCK_PORT}`,
    reuseExistingServer: !process.env.CI,
    timeout: 120_000,
    env: { VITE_USE_MOCK_API: 'true' },
  },
]

const projects = [
  {
    name: 'chromium',
    testIgnore: /(\.real|responsive)\.spec\.js$/,
    use: {
      ...devices['Desktop Chrome'],
      baseURL: `http://127.0.0.1:${MOCK_PORT}`,
    },
  },
  // Responsive checks on emulated phone and tablet (Chromium engine).
  ...[
    ['mobile-pixel-7', devices['Pixel 7']],
    ['tablet-galaxy-tab-s4', devices['Galaxy Tab S4']],
  ].map(([name, device]) => ({
    name,
    testMatch: /responsive\.spec\.js$/,
    use: { ...device, baseURL: `http://127.0.0.1:${MOCK_PORT}` },
  })),
]

if (useRealApi) {
  webServers.push({
    command: `npm run dev -- --host 127.0.0.1 --port ${REAL_PORT} --strictPort`,
    url: `http://127.0.0.1:${REAL_PORT}`,
    reuseExistingServer: !process.env.CI,
    timeout: 120_000,
    env: { VITE_USE_MOCK_API: 'false' },
  })

  projects.push({
    name: 'real-api',
    testMatch: /\.real\.spec\.js$/,
    use: {
      ...devices['Desktop Chrome'],
      baseURL: `http://127.0.0.1:${REAL_PORT}`,
    },
  })
}

export default defineConfig({
  testDir: './e2e',
  timeout: 30_000,
  retries: process.env.CI ? 1 : 0,
  // The existing scenarios describe the Russian interface; a test can still
  // pick another language through the switcher.
  use: { trace: 'on-first-retry', locale: 'ru-RU' },
  webServer: webServers,
  projects,
})
