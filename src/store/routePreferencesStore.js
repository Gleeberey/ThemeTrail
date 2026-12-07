import { create } from 'zustand'

import { getCities } from '../services/routeService'

const defaultPreferences = {
  // Theme slug of the route shown on the home page (history | architecture | heritage).
  selectedThemeSlug: 'history',
  duration: 120,
  startPoint: '',
}

export const useRoutePreferencesStore = create((set, get) => ({
  // Selected city (real API id). null until cities are loaded.
  cityId: null,
  cities: [],
  citiesStatus: 'idle', // idle | loading | loaded | error

  ...defaultPreferences,

  setCityId: (cityId) => set({ cityId }),

  /** Loads cities once; the first city becomes the default selection. */
  loadCities: async ({ force = false } = {}) => {
    const { citiesStatus } = get()

    if (!force && (citiesStatus === 'loading' || citiesStatus === 'loaded')) {
      return
    }

    set({ citiesStatus: 'loading' })

    try {
      const cities = await getCities()
      const { cityId } = get()
      const isValid = cities.some((city) => city.id === cityId)

      set({
        cities,
        citiesStatus: 'loaded',
        cityId: isValid ? cityId : (cities[0]?.id ?? null),
      })
    } catch {
      set({ citiesStatus: 'error' })
    }
  },

  setSelectedThemeSlug: (selectedThemeSlug) => set({ selectedThemeSlug }),

  setDuration: (duration) => set({ duration }),

  setStartPoint: (startPoint) => set({ startPoint }),

  resetPreferences: () => set({ ...defaultPreferences }),
}))
