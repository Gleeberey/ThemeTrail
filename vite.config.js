import { rmSync } from 'node:fs'
import path from 'node:path'
import process from 'node:process'
import react from '@vitejs/plugin-react'
import { defineConfig, loadEnv } from 'vite'
import { VitePWA } from 'vite-plugin-pwa'

import { isOfflineCatalogRequest } from './src/pwa/cacheRules.js'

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

const DAY = 24 * 60 * 60

// Installable app with offline reading. The service worker precaches the app
// shell and keeps what the user has already opened: catalogue answers from the
// API (network first, so fresh data wins when online), Commons photos and the
// OpenStreetMap tiles that were on screen (no tile prefetching, as the OSM tile
// policy requires). Weather, directions, the walk planner and admin calls are
// never cached. PWA_SELF_DESTROY=true builds a worker that unregisters itself
// and clears its caches on every device (the kill switch).
function pwa(env) {
  return VitePWA({
    // The mock API uses its own service worker (MSW) on the same scope.
    disable: env.VITE_USE_MOCK_API === 'true',
    selfDestroying: env.PWA_SELF_DESTROY === 'true',
    registerType: 'autoUpdate',
    injectRegister: 'script-defer',
    includeAssets: ['favicon.svg', 'apple-touch-icon.png'],
    manifest: {
      name: 'ThemeTrail',
      short_name: 'ThemeTrail',
      description: 'Thematic walking routes in European cities',
      lang: 'en',
      start_url: '/',
      scope: '/',
      display: 'standalone',
      background_color: '#faf9f6',
      theme_color: '#426653',
      icons: [
        { src: '/pwa-192x192.png', sizes: '192x192', type: 'image/png' },
        { src: '/pwa-512x512.png', sizes: '512x512', type: 'image/png' },
        {
          src: '/pwa-maskable-512x512.png',
          sizes: '512x512',
          type: 'image/png',
          purpose: 'maskable',
        },
      ],
    },
    workbox: {
      globPatterns: ['**/*.{js,css,html,svg,png,woff2}'],
      navigateFallback: '/index.html',
      navigateFallbackDenylist: [/^\/api\//, /^\/health\//],
      cleanupOutdatedCaches: true,
      clientsClaim: true,
      skipWaiting: true,
      runtimeCaching: [
        {
          urlPattern: isOfflineCatalogRequest,
          handler: 'NetworkFirst',
          method: 'GET',
          options: {
            cacheName: 'themetrail-api',
            networkTimeoutSeconds: 5,
            expiration: { maxEntries: 300, maxAgeSeconds: 14 * DAY },
            cacheableResponse: { statuses: [200] },
          },
        },
        {
          urlPattern: ({ url }) => url.hostname === 'upload.wikimedia.org',
          handler: 'CacheFirst',
          options: {
            cacheName: 'themetrail-photos',
            expiration: {
              maxEntries: 150,
              maxAgeSeconds: 30 * DAY,
              purgeOnQuotaError: true,
            },
            cacheableResponse: { statuses: [0, 200] },
          },
        },
        {
          urlPattern: ({ url }) => url.hostname === 'tile.openstreetmap.org',
          handler: 'CacheFirst',
          options: {
            cacheName: 'themetrail-map-tiles',
            expiration: {
              maxEntries: 400,
              maxAgeSeconds: 7 * DAY,
              purgeOnQuotaError: true,
            },
            cacheableResponse: { statuses: [0, 200] },
          },
        },
      ],
    },
  })
}

// https://vite.dev/config/
export default defineConfig(({ mode }) => {
  const env = { ...loadEnv(mode, process.cwd(), ''), ...process.env }
  return {
    plugins: [react(), omitMockWorker(), pwa(env)],

    server: {
      proxy: {
        '/api': proxyOptions,
        '/health': proxyOptions,
      },
    },
  }
})
