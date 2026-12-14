import { describe, expect, it } from 'vitest'

import {
  DISTANCE_RANGES,
  DURATION_RANGES,
  filterRoutesByRanges,
  findRange,
} from './routeFilters'

const routes = [
  { id: 1, distanceMeters: null, durationMinutes: null },
  { id: 2, distanceMeters: 1500, durationMinutes: 30 },
  { id: 3, distanceMeters: 2000, durationMinutes: 45 },
  { id: 4, distanceMeters: 3200, durationMinutes: 60 },
  { id: 5, distanceMeters: 6001, durationMinutes: 120 },
]
const ids = (list) => list.map((route) => route.id)

describe('filterRoutesByRanges', () => {
  it('keeps everything, even routes without values, for "any"', () => {
    expect(ids(filterRoutesByRanges(routes, {}))).toEqual([1, 2, 3, 4, 5])
    expect(ids(filterRoutesByRanges(routes, { distance: 'bogus' }))).toEqual([
      1, 2, 3, 4, 5,
    ])
  })

  it('filters by distance with inclusive upper bounds and no missing values', () => {
    expect(ids(filterRoutesByRanges(routes, { distance: '0-2' }))).toEqual([
      2, 3,
    ])
    expect(ids(filterRoutesByRanges(routes, { distance: '2-4' }))).toEqual([4])
    expect(ids(filterRoutesByRanges(routes, { distance: '6-' }))).toEqual([5])
  })

  it('combines distance and duration', () => {
    expect(
      ids(filterRoutesByRanges(routes, { distance: '0-2', duration: '0-45' })),
    ).toEqual([2, 3])
    expect(
      ids(filterRoutesByRanges(routes, { distance: '2-4', duration: '90-' })),
    ).toEqual([])
    expect(ids(filterRoutesByRanges(routes, { duration: '45-90' }))).toEqual([
      4,
    ])
  })
})

describe('findRange', () => {
  it('returns null for unknown values', () => {
    expect(findRange(DISTANCE_RANGES, '2-4')?.min).toBe(2)
    expect(findRange(DURATION_RANGES, '2-4')).toBeNull()
    expect(findRange(DURATION_RANGES, null)).toBeNull()
  })
})
