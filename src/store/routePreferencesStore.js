import { create } from 'zustand'

import { getContentLanguage } from '../services/apiClient'
import { getCities } from '../services/routeService'

const defaultPreferences = {
  // Theme slug of the route shown on the home page (history | architecture | heritage).
  selectedThemeSlug: 'history',
  duration: 120,
  // Start of a planned walk: { kind: 'place' | 'location' | 'map', latitude,
  // longitude, placeId? } or null. Kept in memory only, never persisted.
  startPoint: null,
}

export const useRoutePreferencesStore = create((set, get) => ({
  // Selected city (real API id). null until cities are loaded.
  cityId: null,
  cities: [],
  citiesStatus: 'idle', // idle | loading | loaded | error
  // Language of the loaded city names: another interface language reloads them.
  citiesLanguage: null,

  ...defaultPreferences,

  setCityId: (cityId) => set({ cityId }),

  /** Loads cities once per language; the first city becomes the default selection. */
  loadCities: async ({ force = false } = {}) => {
    const { citiesStatus, citiesLanguage } = get()
    const language = getContentLanguage()

    if (
      !force &&
      citiesLanguage === language &&
      (citiesStatus === 'loading' || citiesStatus === 'loaded')
    ) {
      return
    }

    // Keep the current list visible while names in the new language load.
    set({ citiesStatus: 'loading', citiesLanguage: language })

    try {
      const cities = await getCities()
      // A newer request (another language) owns the state now.
      if (get().citiesLanguage !== language) return
      const { cityId } = get()
      const isValid = cities.some((city) => city.id === cityId)

      set({
        cities,
        citiesStatus: 'loaded',
        cityId: isValid ? cityId : (cities[0]?.id ?? null),
      })
    } catch {
      if (get().citiesLanguage === language) set({ citiesStatus: 'error' })
    }
  },

  setSelectedThemeSlug: (selectedThemeSlug) => set({ selectedThemeSlug }),

  setDuration: (duration) => set({ duration }),

  setStartPoint: (startPoint) => set({ startPoint }),

  resetPreferences: () => set({ ...defaultPreferences }),
}))
