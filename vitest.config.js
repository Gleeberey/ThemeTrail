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
  },
})
