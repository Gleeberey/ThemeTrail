import '@testing-library/jest-dom/vitest'
import { cleanup } from '@testing-library/react'
import { afterAll, afterEach, beforeAll } from 'vitest'

import i18n from '../i18n'
import { server } from '../mocks/server'
import { useCustomRoutesStore } from '../store/customRoutesStore'
import { useFavoritesStore } from '../store/favoritesStore'
import { useRoutePreferencesStore } from '../store/routePreferencesStore'

// Any request without a handler fails the test instead of hitting a network.
beforeAll(async () => {
  server.listen({ onUnhandledRequest: 'error' })
  // jsdom reports an English browser; the existing tests describe the Russian UI.
  await i18n.changeLanguage('ru')
})

afterEach(() => {
  cleanup()
  server.resetHandlers()
  if (i18n.language !== 'ru') void i18n.changeLanguage('ru')
  useRoutePreferencesStore.setState(useRoutePreferencesStore.getInitialState())
  window.localStorage.clear()
  useFavoritesStore.setState({ routeIds: [] })
  useCustomRoutesStore.setState({ routes: [] })
})

afterAll(() => server.close())
