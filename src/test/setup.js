import '@testing-library/jest-dom/vitest'
import { cleanup } from '@testing-library/react'
import { afterAll, afterEach, beforeAll } from 'vitest'

import { server } from '../mocks/server'
import { useRoutePreferencesStore } from '../store/routePreferencesStore'

// Any request without a handler fails the test instead of hitting a network.
beforeAll(() => server.listen({ onUnhandledRequest: 'error' }))

afterEach(() => {
  cleanup()
  server.resetHandlers()
  useRoutePreferencesStore.setState(useRoutePreferencesStore.getInitialState())
})

afterAll(() => server.close())
