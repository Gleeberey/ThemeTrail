import { rmSync } from 'node:fs'
import path from 'node:path'
import process from 'node:process'
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

const apiTarget = process.env.API_PROXY_TARGET ?? 'https://localhost:7025'

// The local ASP.NET Core dev certificate is self-signed, so certificate
// verification is skipped for the dev proxy only (never in production builds).
const proxyOptions = { target: apiTarget, changeOrigin: true, secure: false }

// public/mockServiceWorker.js is copied into dist/ verbatim; drop it from
// builds that do not use the mock API so nothing mock-related is deployed.
function omitMockWorker() {
  let outDir
  return {
    name: 'omit-mock-service-worker',
    apply: 'build',
    configResolved(config) {
      outDir = path.resolve(config.root, config.build.outDir)
      // config.env includes values from .env files as well as the process environment.
      if (config.env.VITE_USE_MOCK_API === 'true') outDir = null
    },
    closeBundle() {
      if (outDir)
        rmSync(path.join(outDir, 'mockServiceWorker.js'), { force: true })
    },
  }
}

// https://vite.dev/config/
export default defineConfig({
  plugins: [react(), omitMockWorker()],

  server: {
    proxy: {
      '/api': proxyOptions,
      '/health': proxyOptions,
    },
  },
})
