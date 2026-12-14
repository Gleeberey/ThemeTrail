import { afterEach, describe, expect, it, vi } from 'vitest'

import {
  CUSTOM_ROUTES_KEY,
  MAX_CUSTOM_ROUTES,
  normalizeName,
  useCustomRoutesStore,
} from './customRoutesStore'

const state = () => useCustomRoutesStore.getState()
const stored = () => JSON.parse(window.localStorage.getItem(CUSTOM_ROUTES_KEY))
const draft = (overrides = {}) => ({
  name: 'Old town',
  cityId: 1,
  placeIds: [3, 1, 2],
  mode: 'cycling',
  ...overrides,
})

describe('customRoutesStore', () => {
  afterEach(() => vi.restoreAllMocks())

  it('adds a route, trims the name and persists the versioned value', () => {
    const result = state().add(draft({ name: '  Old town  ' }))

    expect(result.ok).toBe(true)
    expect(state().routes).toHaveLength(1)
    expect(state().routes[0]).toMatchObject({
      name: 'Old town',
      cityId: 1,
      placeIds: [3, 1, 2],
      mode: 'cycling',
    })
    expect(state().routes[0].id).toBeTruthy()
    expect(Date.parse(state().routes[0].createdAt)).not.toBeNaN()
    expect(stored().version).toBe(1)
    expect(stored().routes).toHaveLength(1)
  })

  it('puts the newest route first', () => {
    state().add(draft({ name: 'A' }))
    state().add(draft({ name: 'B' }))
    expect(state().routes.map((r) => r.name)).toEqual(['B', 'A'])
  })

  it('validates names, stops and the limit', () => {
    expect(state().add(draft({ name: '   ' }))).toEqual({
      ok: false,
      error: 'name',
    })
    expect(state().add(draft({ name: 'x'.repeat(81) })).error).toBe('name')
    expect(state().add(draft({ placeIds: [1] })).error).toBe('stops')
    expect(state().add(draft({ placeIds: [1, 1] })).error).toBe('stops')
    expect(state().add(draft({ placeIds: [0, 2] })).error).toBe('stops')
    expect(state().routes).toEqual([])
    expect(normalizeName(123)).toBeNull()
    expect(normalizeName('x'.repeat(80))).toHaveLength(80)

    for (let i = 0; i < MAX_CUSTOM_ROUTES; i += 1) state().add(draft())
    expect(state().add(draft()).error).toBe('limit')
    expect(state().routes).toHaveLength(MAX_CUSTOM_ROUTES)
  })

  it('renames and removes routes', () => {
    const { route } = state().add(draft())

    expect(state().rename(route.id, ' ')).toEqual({ ok: false, error: 'name' })
    expect(state().rename('nope', 'X').error).toBe('missing')
    expect(state().rename(route.id, ' New ')).toEqual({ ok: true, name: 'New' })
    expect(state().routes[0].name).toBe('New')
    expect(stored().routes[0].name).toBe('New')

    state().remove('nope')
    expect(state().routes).toHaveLength(1)
    state().remove(route.id)
    expect(state().routes).toEqual([])
    expect(stored().routes).toEqual([])
  })

  it('reload ignores corrupted and invalid stored data', () => {
    const good = { ...draft(), id: 'a', createdAt: '2026-01-01T00:00:00Z' }
    window.localStorage.setItem(
      CUSTOM_ROUTES_KEY,
      JSON.stringify({
        version: 1,
        routes: [
          good,
          good,
          null,
          { ...good, id: 'b', name: '' },
          { ...good, id: 'c', mode: 'flying' },
        ],
      }),
    )
    state().reload()
    expect(state().routes.map((r) => r.id)).toEqual(['a', 'c'])
    expect(state().routes[1].mode).toBe('walking')

    window.localStorage.setItem(CUSTOM_ROUTES_KEY, '{broken')
    state().reload()
    expect(state().routes).toEqual([])

    window.localStorage.setItem(
      CUSTOM_ROUTES_KEY,
      JSON.stringify({ version: 2, routes: [good] }),
    )
    state().reload()
    expect(state().routes).toEqual([])

    window.localStorage.setItem(
      CUSTOM_ROUTES_KEY,
      JSON.stringify({ version: 1, routes: 'x' }),
    )
    state().reload()
    expect(state().routes).toEqual([])
  })

  it('keeps working in memory when storage throws', () => {
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('quota')
    })
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('blocked')
    })

    expect(state().add(draft()).ok).toBe(true)
    expect(state().routes).toHaveLength(1)
    state().reload()
    expect(state().routes).toEqual([])
  })

  it('falls back when crypto.randomUUID is unavailable', () => {
    vi.spyOn(crypto, 'randomUUID').mockImplementation(() => {
      throw new Error('insecure')
    })
    const { route } = state().add(draft())
    expect(route.id).toMatch(/^r-/)
  })

  it('syncs on storage events of its key and on clear', () => {
    const route = { ...draft(), id: 'z', createdAt: '2026-01-01T00:00:00Z' }
    window.localStorage.setItem(
      CUSTOM_ROUTES_KEY,
      JSON.stringify({ version: 1, routes: [route] }),
    )

    window.dispatchEvent(new StorageEvent('storage', { key: 'other' }))
    expect(state().routes).toEqual([])

    window.dispatchEvent(
      new StorageEvent('storage', { key: CUSTOM_ROUTES_KEY }),
    )
    expect(state().routes).toHaveLength(1)

    window.localStorage.clear()
    window.dispatchEvent(new StorageEvent('storage', { key: null }))
    expect(state().routes).toEqual([])
  })
})
