import { create } from 'zustand'

import { normalizeTravelMode } from '../utils/travelModes'

export const CUSTOM_ROUTES_KEY = 'themetrail.customRoutes'
export const MAX_CUSTOM_ROUTES = 50
export const MAX_NAME_LENGTH = 80
export const MIN_STOPS = 2
export const MAX_STOPS = 12

function isValidId(value) {
  return Number.isSafeInteger(value) && value > 0
}

/** Trimmed name of 1-80 characters, or null when it is not acceptable. */
export function normalizeName(name) {
  if (typeof name !== 'string') return null
  const trimmed = name.trim()
  return trimmed.length >= 1 && trimmed.length <= MAX_NAME_LENGTH
    ? trimmed
    : null
}

function createId() {
  try {
    if (typeof crypto?.randomUUID === 'function') return crypto.randomUUID()
  } catch {
    // Insecure context: fall through to the fallback.
  }
  return `r-${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 10)}`
}

/** A valid stored route or null; everything is re-validated on read. */
function sanitizeRoute(item) {
  if (!item || typeof item !== 'object') return null

  const name = normalizeName(item.name)
  const placeIds = Array.isArray(item.placeIds) ? item.placeIds : []
  if (
    !name ||
    typeof item.id !== 'string' ||
    !item.id ||
    !isValidId(item.cityId) ||
    placeIds.length < MIN_STOPS ||
    placeIds.length > MAX_STOPS ||
    !placeIds.every(isValidId) ||
    new Set(placeIds).size !== placeIds.length
  ) {
    return null
  }

  return {
    id: item.id,
    name,
    cityId: item.cityId,
    placeIds: [...placeIds],
    mode: normalizeTravelMode(item.mode),
    createdAt: typeof item.createdAt === 'string' ? item.createdAt : '',
  }
}

function sanitize(routes) {
  if (!Array.isArray(routes)) return []

  const seen = new Set()
  const result = []
  for (const item of routes) {
    const route = sanitizeRoute(item)
    if (route && !seen.has(route.id)) {
      seen.add(route.id)
      result.push(route)
    }
  }
  return result.slice(0, MAX_CUSTOM_ROUTES)
}

function parse(raw) {
  if (typeof raw !== 'string') return []

  try {
    const value = JSON.parse(raw)

    return value && typeof value === 'object' && value.version === 1
      ? sanitize(value.routes)
      : []
  } catch {
    return []
  }
}

function readStorage() {
  try {
    return parse(window.localStorage.getItem(CUSTOM_ROUTES_KEY))
  } catch {
    // Storage is blocked (private mode, policy): work in memory only.
    return []
  }
}

function writeStorage(routes) {
  try {
    window.localStorage.setItem(
      CUSTOM_ROUTES_KEY,
      JSON.stringify({ version: 1, routes }),
    )
  } catch {
    // Quota exceeded or storage unavailable: keep the in-memory state.
  }
}

export const useCustomRoutesStore = create((set, get) => {
  const commit = (routes) => {
    set({ routes })
    writeStorage(routes)
  }

  return {
    // Newest first.
    routes: readStorage(),

    /**
     * @returns {{ ok: true, route: object } | { ok: false,
     *   error: 'name' | 'stops' | 'limit' }}
     */
    add: ({ name, cityId, placeIds, mode }) => {
      const clean = normalizeName(name)
      if (!clean) return { ok: false, error: 'name' }
      if (get().routes.length >= MAX_CUSTOM_ROUTES) {
        return { ok: false, error: 'limit' }
      }

      const route = sanitizeRoute({
        id: createId(),
        name: clean,
        cityId,
        placeIds,
        mode,
        createdAt: new Date().toISOString(),
      })
      if (!route) return { ok: false, error: 'stops' }

      commit([route, ...get().routes])
      return { ok: true, route }
    },

    rename: (id, name) => {
      const clean = normalizeName(name)
      if (!clean) return { ok: false, error: 'name' }
      if (!get().routes.some((route) => route.id === id)) {
        return { ok: false, error: 'missing' }
      }

      commit(
        get().routes.map((route) =>
          route.id === id ? { ...route, name: clean } : route,
        ),
      )
      return { ok: true, name: clean }
    },

    remove: (id) => {
      if (get().routes.some((route) => route.id === id)) {
        commit(get().routes.filter((route) => route.id !== id))
      }
    },

    /** Re-reads the stored value (another tab changed it). */
    reload: () => set({ routes: readStorage() }),
  }
})

if (typeof window !== 'undefined') {
  window.addEventListener('storage', (event) => {
    // key === null: the whole storage was cleared.
    if (event.key === null || event.key === CUSTOM_ROUTES_KEY) {
      useCustomRoutesStore.getState().reload()
    }
  })
}
