import { HttpResponse, http } from 'msw'
import { describe, expect, it } from 'vitest'

import { problemDetails } from '../mocks/fixtures'
import { setContentLanguage } from '../services/apiClient'
import { server } from '../mocks/server'
import { useRoutePreferencesStore } from './routePreferencesStore'

const twoCities = [
  { id: 1, name: 'Vilnius', countryCode: 'LT' },
  { id: 2, name: 'Riga', countryCode: 'LV' },
]

function serveCities(body, init) {
  let calls = 0
  server.use(
    http.get('*/api/cities', () => {
      calls += 1
      return HttpResponse.json(body, init)
    }),
  )
  return () => calls
}

const store = () => useRoutePreferencesStore.getState()

describe('routePreferencesStore', () => {
  it('loads cities and selects the first one by default', async () => {
    serveCities(twoCities)

    await store().loadCities()

    expect(store().citiesStatus).toBe('loaded')
    expect(store().cities).toEqual(twoCities)
    expect(store().cityId).toBe(1)
  })

  it('keeps a previously selected city that still exists', async () => {
    serveCities(twoCities)
    store().setCityId(2)

    await store().loadCities()

    expect(store().cityId).toBe(2)
  })

  it('falls back to the first city when the selection no longer exists', async () => {
    serveCities(twoCities)
    store().setCityId(99)

    await store().loadCities()

    expect(store().cityId).toBe(1)
  })

  it('selects nothing when the API returns no cities', async () => {
    serveCities([])

    await store().loadCities()

    expect(store().cityId).toBeNull()
    expect(store().citiesStatus).toBe('loaded')
  })

  it('loads only once unless forced', async () => {
    const calls = serveCities(twoCities)

    await Promise.all([store().loadCities(), store().loadCities()])
    await store().loadCities()
    expect(calls()).toBe(1)

    await store().loadCities({ force: true })
    expect(calls()).toBe(2)
  })

  it('reloads the cities in a new interface language and ignores a stale answer', async () => {
    const languages = []
    server.use(
      http.get('*/api/cities', ({ request }) => {
        const lang = new URL(request.url).searchParams.get('lang') ?? 'ru'
        languages.push(lang)
        return HttpResponse.json([
          {
            id: 1,
            name: 'Vilnius',
            countryCode: 'LT',
            displayName: `Vilnius-${lang}`,
          },
        ])
      }),
    )

    try {
      await store().loadCities()
      setContentLanguage('en')
      const english = store().loadCities()
      // A second call in the same language while loading does nothing.
      await store().loadCities()
      await english
      expect(store().cities[0].displayName).toBe('Vilnius-en')
      expect(store().citiesLanguage).toBe('en')

      // An answer that arrives after the language changed again is dropped.
      const stale = store().loadCities({ force: true })
      setContentLanguage('ru')
      useRoutePreferencesStore.setState({ citiesLanguage: 'ru' })
      await stale
      expect(store().cities[0].displayName).toBe('Vilnius-en')
      expect(languages).toEqual(['ru', 'en', 'en'])
    } finally {
      setContentLanguage('ru')
    }
  })

  it('reports an error status when the request fails and can retry', async () => {
    serveCities(problemDetails(500, 'boom'), { status: 500 })

    await store().loadCities()
    expect(store().citiesStatus).toBe('error')

    serveCities(twoCities)
    await store().loadCities()
    expect(store().citiesStatus).toBe('loaded')
  })

  it('updates and resets the walking preferences', () => {
    store().setSelectedThemeSlug('heritage')
    store().setDuration(90)
    const start = { kind: 'map', latitude: 54.6872, longitude: 25.2797 }
    store().setStartPoint(start)

    expect(store()).toMatchObject({
      selectedThemeSlug: 'heritage',
      duration: 90,
      startPoint: start,
    })

    store().resetPreferences()

    expect(store()).toMatchObject({
      selectedThemeSlug: 'history',
      duration: 120,
      startPoint: null,
    })
  })
})
