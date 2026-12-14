import { describe, expect, it } from 'vitest'

import i18n from '../i18n'

import {
  chooseModeView,
  getFootLinks,
  choosePolyline,
  formatDistance,
  formatDuration,
  getBounds,
  getMappablePlaces,
  getRouteStats,
  hasCoordinates,
  orderPlaces,
  sanitizePathCoordinates,
  truncateText,
} from './routeMap'
import { normalizeTravelMode } from './travelModes'

const place = (id, visitOrder, latitude = null, longitude = null) => ({
  id,
  visitOrder,
  latitude,
  longitude,
})

describe('orderPlaces', () => {
  it('sorts by visitOrder, numbers from 1 and does not mutate the input', () => {
    const input = [place(1, 3), place(2, 1), place(3, 2)]
    const ordered = orderPlaces(input)

    expect(ordered.map((p) => [p.id, p.number])).toEqual([
      [2, 1],
      [3, 2],
      [1, 3],
    ])
    expect(input.map((p) => p.id)).toEqual([1, 2, 3])
  })

  it('returns an empty list for missing places', () => {
    expect(orderPlaces(undefined)).toEqual([])
  })
})

describe('coordinates', () => {
  it('accepts valid numbers and rejects null, NaN, strings and out-of-range values', () => {
    expect(hasCoordinates({ latitude: 54.68, longitude: 25.28 })).toBe(true)
    expect(hasCoordinates({ latitude: 0, longitude: 0 })).toBe(true)
    expect(hasCoordinates({ latitude: null, longitude: 25 })).toBe(false)
    expect(hasCoordinates({ latitude: 54, longitude: undefined })).toBe(false)
    expect(hasCoordinates({ latitude: NaN, longitude: 25 })).toBe(false)
    expect(hasCoordinates({ latitude: '54.6', longitude: 25 })).toBe(false)
    expect(hasCoordinates({ latitude: 91, longitude: 25 })).toBe(false)
    expect(hasCoordinates({ latitude: 54, longitude: 181 })).toBe(false)
  })

  it('skips places without coordinates but keeps the order and numbers', () => {
    const ordered = orderPlaces([
      place(1, 1, 54.6, 25.2),
      place(2, 2),
      place(3, 3, 54.7, 25.3),
    ])

    expect(getMappablePlaces(ordered).map((p) => [p.id, p.number])).toEqual([
      [1, 1],
      [3, 3],
    ])
  })

  it('drops malformed path points', () => {
    expect(
      sanitizePathCoordinates([
        [54.6, 25.2],
        [1],
        'x',
        [null, 2],
        [54.7, 25.3],
      ]),
    ).toEqual([
      [54.6, 25.2],
      [54.7, 25.3],
    ])
    expect(sanitizePathCoordinates(null)).toEqual([])
  })
})

describe('choosePolyline', () => {
  const stops = [place(1, 1, 54.6, 25.2), place(2, 2, 54.7, 25.3)]

  it('prefers the walking path when it has at least two points', () => {
    const coordinates = [
      [54.6, 25.2],
      [54.65, 25.25],
      [54.7, 25.3],
    ]
    expect(choosePolyline({ coordinates }, stops)).toEqual({
      kind: 'path',
      positions: coordinates,
    })
  })

  it('falls back to a straight line through the stops when the path is null or too short', () => {
    const expected = {
      kind: 'approximate',
      positions: [
        [54.6, 25.2],
        [54.7, 25.3],
      ],
    }
    expect(choosePolyline(null, stops)).toEqual(expected)
    expect(choosePolyline({ coordinates: [[54.6, 25.2]] }, stops)).toEqual(
      expected,
    )
    expect(choosePolyline(undefined, stops)).toEqual(expected)
  })

  it('draws nothing for fewer than two stops without a path', () => {
    expect(choosePolyline(null, stops.slice(0, 1))).toEqual({
      kind: 'none',
      positions: [],
    })
  })
})

describe('getBounds', () => {
  it('returns the bounding box of all positions', () => {
    expect(
      getBounds([
        [54.6, 25.3],
        [54.8, 25.1],
        [54.7, 25.2],
      ]),
    ).toEqual([
      [54.6, 25.1],
      [54.8, 25.3],
    ])
  })

  it('returns null for no positions and a degenerate box for one', () => {
    expect(getBounds([])).toBeNull()
    expect(getBounds([[54.6, 25.2]])).toEqual([
      [54.6, 25.2],
      [54.6, 25.2],
    ])
  })
})

describe('formatting', () => {
  it('formats distance in metres and kilometres with a decimal comma', () => {
    expect(formatDistance(850, i18n.t, 'ru')).toBe('850 м')
    expect(formatDistance(2140, i18n.t, 'ru')).toBe('2,1 км')
    expect(formatDistance(3000, i18n.t, 'ru')).toBe('3 км')
    expect(formatDistance(null, i18n.t, 'ru')).toBeNull()
    expect(formatDistance(0, i18n.t, 'ru')).toBeNull()
  })

  it('formats distance with the numbers and units of the language', () => {
    const t = i18n.getFixedT('en')
    expect(formatDistance(2140, t, 'en')).toBe('2.1 km')
    expect(formatDistance(850, t, 'en')).toBe('850 m')
    expect(formatDistance(2140, i18n.getFixedT('de'), 'de')).toBe('2,1 km')
    expect(formatDuration(65, t, 'en')).toBe('1 h 5 min')
  })

  it('formats duration in minutes and hours', () => {
    expect(formatDuration(31, i18n.t, 'ru')).toBe('31 мин')
    expect(formatDuration(60, i18n.t, 'ru')).toBe('1 ч')
    expect(formatDuration(65, i18n.t, 'ru')).toBe('1 ч 5 мин')
    expect(formatDuration(undefined, i18n.t, 'ru')).toBeNull()
  })

  it('prefers path values over route values', () => {
    const route = { distanceMeters: 5000, durationMinutes: 60 }
    expect(
      getRouteStats(route, { distanceMeters: 2140, durationMinutes: 31 }),
    ).toEqual({
      distanceMeters: 2140,
      durationMinutes: 31,
    })
    expect(getRouteStats(route, null)).toEqual({
      distanceMeters: 5000,
      durationMinutes: 60,
    })
    expect(getRouteStats({}, undefined)).toEqual({
      distanceMeters: null,
      durationMinutes: null,
    })
  })

  it('truncates long text at a word boundary', () => {
    expect(truncateText('short', 10)).toBe('short')
    expect(truncateText('one two three four five', 14)).toBe('one two three…')
    expect(truncateText(null)).toBe('')
  })
})

describe('chooseModeView', () => {
  const places = [
    { id: 1, latitude: 54.68, longitude: 25.28 },
    { id: 2, latitude: 54.69, longitude: 25.29 },
  ]
  const route = {
    distanceMeters: 900,
    durationMinutes: 15,
    path: {
      coordinates: [
        [54.68, 25.28],
        [54.685, 25.285],
        [54.69, 25.29],
      ],
      distanceMeters: 1200,
      durationMinutes: 18,
    },
  }
  const directions = {
    coordinates: [
      [54.68, 25.28],
      [54.69, 25.29],
    ],
    distanceMeters: 3000,
    durationSeconds: 600,
  }
  const base = { route, mappablePlaces: places, directionsError: null }

  it('prefers computed directions for every mode', () => {
    const view = chooseModeView({
      ...base,
      mode: 'driving',
      directions,
      isLoading: false,
    })
    expect(view).toMatchObject({
      status: 'computed',
      distanceMeters: 3000,
      durationMinutes: 10,
    })
    expect(view.line.kind).toBe('path')
  })

  it('shows the stored walking path while walking directions load or fail', () => {
    const loading = chooseModeView({
      ...base,
      mode: 'walking',
      directions: null,
      isLoading: true,
    })
    expect(loading).toMatchObject({
      status: 'loading',
      distanceMeters: 1200,
      durationMinutes: 18,
    })
    expect(loading.line.positions).toHaveLength(3)

    const failed = chooseModeView({
      ...base,
      mode: 'walking',
      directions: null,
      isLoading: false,
      directionsError: { status: 503 },
    })
    expect(failed.status).toBe('unavailable')
    expect(failed.line.kind).toBe('path')
  })

  it('never draws a line for cycling or driving without computed directions', () => {
    for (const [error, status] of [
      [{ status: 404 }, 'no-route'],
      [{ status: 503 }, 'unavailable'],
      [{ status: 0 }, 'unavailable'],
    ]) {
      const view = chooseModeView({
        ...base,
        mode: 'cycling',
        directions: null,
        isLoading: false,
        directionsError: error,
      })
      expect(view).toMatchObject({
        status,
        distanceMeters: null,
        durationMinutes: null,
      })
      expect(view.line).toEqual({ kind: 'none', positions: [] })
    }
  })

  it('ignores directions with an unusable geometry', () => {
    const view = chooseModeView({
      ...base,
      mode: 'driving',
      directions: { ...directions, coordinates: [[91, 0]] },
      isLoading: false,
    })
    expect(view.line.kind).toBe('none')
  })
})

describe('getFootLinks', () => {
  const places = [
    { id: 1, latitude: 54.68, longitude: 25.28 },
    { id: 2, latitude: 54.69, longitude: 25.29 },
  ]

  it('links the access point to the place for stops that must be finished on foot', () => {
    const links = getFootLinks(
      {
        stops: [
          {
            placeId: 1,
            accessPoint: [54.68, 25.28],
            walkingDistanceMeters: 3,
            finishOnFoot: false,
          },
          {
            placeId: 2,
            accessPoint: [54.691, 25.29],
            walkingDistanceMeters: 111,
            finishOnFoot: true,
          },
        ],
      },
      places,
    )
    expect(links).toEqual([
      {
        placeId: 2,
        positions: [
          [54.691, 25.29],
          [54.69, 25.29],
        ],
        meters: 111,
      },
    ])
  })

  it('skips unknown places and invalid access points', () => {
    expect(getFootLinks(null, places)).toEqual([])
    expect(
      getFootLinks(
        {
          stops: [
            { placeId: 9, accessPoint: [54.6, 25.2], finishOnFoot: true },
            { placeId: 1, accessPoint: [200, 25.2], finishOnFoot: true },
          ],
        },
        places,
      ),
    ).toEqual([])
  })
})

describe('normalizeTravelMode', () => {
  it('keeps supported modes and defaults to walking', () => {
    expect(normalizeTravelMode('driving')).toBe('driving')
    expect(normalizeTravelMode('cycling')).toBe('cycling')
    expect(normalizeTravelMode('plane')).toBe('walking')
    expect(normalizeTravelMode(null)).toBe('walking')
  })
})

describe('formatDistance for long distances', () => {
  it('rounds to whole kilometres from 100 km on', () => {
    const t = (key, { value }) => `${value} ${key}`
    expect(formatDistance(5_356_512, t, 'ru')).toBe(
      '5\u00a0357 units.kilometers',
    )
    expect(formatDistance(99_940, t, 'en')).toBe('99.9 units.kilometers')
  })
})
