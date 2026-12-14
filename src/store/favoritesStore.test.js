import { afterEach, describe, expect, it, vi } from 'vitest'

import {
  FAVORITES_KEY,
  MAX_FAVORITES,
  useFavoritesStore,
} from './favoritesStore'

const state = () => useFavoritesStore.getState()
const stored = () => JSON.parse(window.localStorage.getItem(FAVORITES_KEY))

describe('favoritesStore', () => {
  afterEach(() => vi.restoreAllMocks())

  it('toggles a route and persists the versioned value', () => {
    state().toggle(3)
    expect(state().isFavorite(3)).toBe(true)
    expect(stored()).toEqual({ version: 1, routeIds: [3] })

    state().toggle(3)
    expect(state().isFavorite(3)).toBe(false)
    expect(stored()).toEqual({ version: 1, routeIds: [] })
  })

  it('keeps the most recent first without duplicates', () => {
    state().add(1)
    state().add(2)
    state().add(3)
    state().add(1)
    expect(state().routeIds).toEqual([1, 3, 2])
  })

  it('ignores invalid ids and removes or clears', () => {
    state().add(-1)
    state().add('abc')
    state().add(1.5)
    expect(state().routeIds).toEqual([])

    state().add('4')
    state().add(5)
    state().remove(99)
    state().remove(4)
    expect(state().routeIds).toEqual([5])

    state().clear()
    state().clear()
    expect(state().routeIds).toEqual([])
  })

  it('never stores more than the limit', () => {
    for (let id = 1; id <= MAX_FAVORITES + 5; id += 1) state().add(id)
    expect(state().routeIds).toHaveLength(MAX_FAVORITES)
    expect(state().routeIds[0]).toBe(MAX_FAVORITES + 5)
  })

  it.each([
    ['not json', '{oops'],
    ['foreign value', '"hello"'],
    ['null', 'null'],
    ['wrong version', '{"version":2,"routeIds":[1]}'],
    ['routeIds not an array', '{"version":1,"routeIds":5}'],
  ])('falls back to empty on %s', (_name, raw) => {
    window.localStorage.setItem(FAVORITES_KEY, raw)
    state().reload()
    expect(state().routeIds).toEqual([])
  })

  it('drops invalid and duplicate entries from stored data', () => {
    window.localStorage.setItem(
      FAVORITES_KEY,
      JSON.stringify({ version: 1, routeIds: [2, 'x', -3, 2, 0, 7, null] }),
    )
    state().reload()
    expect(state().routeIds).toEqual([2, 7])
  })

  it('works in memory when storage is unavailable', () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('blocked')
    })
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('blocked')
    })

    state().reload()
    expect(state().routeIds).toEqual([])
    expect(() => state().add(8)).not.toThrow()
    expect(state().isFavorite(8)).toBe(true)
  })

  it('follows changes made in another tab', () => {
    window.localStorage.setItem(
      FAVORITES_KEY,
      JSON.stringify({ version: 1, routeIds: [9, 4] }),
    )
    window.dispatchEvent(new StorageEvent('storage', { key: FAVORITES_KEY }))
    expect(state().routeIds).toEqual([9, 4])

    window.dispatchEvent(new StorageEvent('storage', { key: 'other' }))
    expect(state().routeIds).toEqual([9, 4])

    window.localStorage.clear()
    window.dispatchEvent(new StorageEvent('storage', { key: null }))
    expect(state().routeIds).toEqual([])
  })
})
