import { create } from 'zustand'

export const FAVORITES_KEY = 'themetrail.favorites'
export const MAX_FAVORITES = 200

function isValidId(value) {
  return Number.isSafeInteger(value) && value > 0
}

/** Unique positive integers, most recent first, at most MAX_FAVORITES. */
function sanitize(ids) {
  if (!Array.isArray(ids)) return []

  return [...new Set(ids.filter(isValidId))].slice(0, MAX_FAVORITES)
}

function parse(raw) {
  if (typeof raw !== 'string') return []

  try {
    const value = JSON.parse(raw)

    return value && typeof value === 'object' && value.version === 1
      ? sanitize(value.routeIds)
      : []
  } catch {
    return []
  }
}

function readStorage() {
  try {
    return parse(window.localStorage.getItem(FAVORITES_KEY))
  } catch {
    // Storage is blocked (private mode, policy): work in memory only.
    return []
  }
}

function writeStorage(routeIds) {
  try {
    window.localStorage.setItem(
      FAVORITES_KEY,
      JSON.stringify({ version: 1, routeIds }),
    )
  } catch {
    // Quota exceeded or storage unavailable: keep the in-memory state.
  }
}

export const useFavoritesStore = create((set, get) => {
  const commit = (routeIds) => {
    set({ routeIds })
    writeStorage(routeIds)
  }

  return {
    routeIds: readStorage(),

    isFavorite: (id) => get().routeIds.includes(Number(id)),

    add: (id) => {
      const value = Number(id)
      if (!isValidId(value)) return

      commit(
        sanitize([value, ...get().routeIds.filter((item) => item !== value)]),
      )
    },

    remove: (id) => {
      const value = Number(id)
      if (get().routeIds.includes(value)) {
        commit(get().routeIds.filter((item) => item !== value))
      }
    },

    toggle: (id) => {
      if (get().isFavorite(id)) get().remove(id)
      else get().add(id)
    },

    clear: () => {
      if (get().routeIds.length > 0) commit([])
    },

    /** Re-reads the stored value (another tab changed it). */
    reload: () => set({ routeIds: readStorage() }),
  }
})

if (typeof window !== 'undefined') {
  window.addEventListener('storage', (event) => {
    // key === null: the whole storage was cleared.
    if (event.key === null || event.key === FAVORITES_KEY) {
      useFavoritesStore.getState().reload()
    }
  })
}
