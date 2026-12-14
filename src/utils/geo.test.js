import { describe, expect, it } from 'vitest'

import { haversineDistance, nearestCity, nearestPlace } from './geo'

describe('haversineDistance', () => {
  it('is zero for the same point', () => {
    expect(haversineDistance(54.68, 25.28, 54.68, 25.28)).toBe(0)
  })

  it('measures Vilnius to Riga at about 262 km', () => {
    const meters = haversineDistance(54.6872, 25.2797, 56.9475, 24.1069)
    expect(meters / 1000).toBeGreaterThan(255)
    expect(meters / 1000).toBeLessThan(270)
  })

  it('measures one degree of latitude at about 111 km', () => {
    expect(haversineDistance(0, 0, 1, 0) / 1000).toBeCloseTo(111.2, 0)
  })
})

describe('nearestPlace / nearestCity', () => {
  const position = { lat: 54.68, lon: 25.28 }
  const places = [
    { id: 1, latitude: 54.7, longitude: 25.3 },
    { id: 2, latitude: 54.681, longitude: 25.281 },
    { id: 3, latitude: null, longitude: null },
  ]

  it('returns the nearest place with its distance', () => {
    const result = nearestPlace(position, places)
    expect(result.place.id).toBe(2)
    expect(result.distance).toBeGreaterThan(0)
    expect(result.distance).toBeLessThan(200)
  })

  it('returns null without a position or candidates', () => {
    expect(nearestPlace(null, places)).toBeNull()
    expect(nearestPlace(position, [])).toBeNull()
    expect(nearestPlace(position, undefined)).toBeNull()
  })

  it('skips cities without coordinates', () => {
    const cities = [
      { id: 1, name: 'A' },
      { id: 2, name: 'B', latitude: 56.9475, longitude: 24.1069 },
    ]
    expect(nearestCity(position, cities).city.id).toBe(2)
    expect(nearestCity(position, [cities[0]])).toBeNull()
  })
})
