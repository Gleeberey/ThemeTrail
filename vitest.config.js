import { defineConfig } from 'vitest/config'
import react from '@vitejs/plugin-react'

export default defineConfig({
  plugins: [react()],

  test: {
    include: ['src/**/*.test.{js,jsx}'],
    environment: 'jsdom',
    setupFiles: ['./src/test/setup.js'],
    // Node's fetch needs an absolute URL; MSW intercepts it before the network.
    env: { VITE_API_BASE_URL: 'http://api.test', VITE_USE_MOCK_API: 'false' },

    // `npx vitest run --coverage` (CI quality gate). Mock-API and test-only
    // code is excluded; the build entry point is covered by Playwright.
    coverage: {
      provider: 'v8',
      include: ['src/**/*.{js,jsx}'],
      exclude: [
        'src/**/*.test.{js,jsx}',
        'src/mocks/**',
        'src/test/**',
        'src/main.jsx',
      ],
      reporter: ['text-summary', 'html', 'lcov', 'json-summary'],
      reportsDirectory: './coverage',
      thresholds: { lines: 80, branches: 80, functions: 80, statements: 80 },
    },
  },
})
