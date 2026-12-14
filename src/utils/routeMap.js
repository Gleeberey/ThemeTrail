/**
 * Pure helpers for the route map: ordering, coordinate filtering, polyline
 * choice and formatting. Kept free of Leaflet so they are easy to test.
 */

/** @typedef {[number, number]} LatLng */

/** @param {unknown} value */
function isFiniteNumber(value) {
  return typeof value === 'number' && Number.isFinite(value)
}

/** @param {unknown} lat @param {unknown} lon */
export function isValidLatLng(lat, lon) {
  return (
    isFiniteNumber(lat) &&
    isFiniteNumber(lon) &&
    Math.abs(lat) <= 90 &&
    Math.abs(lon) <= 180
  )
}

/** @param {{ latitude?: unknown, longitude?: unknown }} place */
export function hasCoordinates(place) {
  return isValidLatLng(place?.latitude, place?.longitude)
}

/**
 * Sorts places by visitOrder (stable, input is not mutated) and attaches the
 * 1-based position in the route as `number`.
 *
 * @template {{ visitOrder: number }} T
 * @param {T[]} places
 * @returns {(T & { number: number })[]}
 */
export function orderPlaces(places) {
  return [...(places ?? [])]
    .sort((a, b) => a.visitOrder - b.visitOrder)
    .map((place, index) => ({ ...place, number: index + 1 }))
}

/** Places that can be drawn on the map, in visit order. */
export function getMappablePlaces(orderedPlaces) {
  return orderedPlaces.filter(hasCoordinates)
}

/**
 * Keeps only valid [lat, lon] pairs of a path.
 * @param {unknown} coordinates
 * @returns {LatLng[]}
 */
export function sanitizePathCoordinates(coordinates) {
  if (!Array.isArray(coordinates)) return []
  return coordinates.filter(
    (pair) => Array.isArray(pair) && isValidLatLng(pair[0], pair[1]),
  )
}

/**
 * Chooses what to draw: the real walking path when the API provides at least
 * two valid points, otherwise an approximate straight line through the stops.
 *
 * @returns {{ kind: 'path' | 'approximate' | 'none', positions: LatLng[] }}
 */
export function choosePolyline(path, mappablePlaces) {
  const pathPositions = sanitizePathCoordinates(path?.coordinates)
  if (pathPositions.length >= 2) {
    return { kind: 'path', positions: pathPositions }
  }

  if (mappablePlaces.length >= 2) {
    return {
      kind: 'approximate',
      positions: mappablePlaces.map((p) => [p.latitude, p.longitude]),
    }
  }

  return { kind: 'none', positions: [] }
}

/**
 * Bounding box of all given positions as [[south, west], [north, east]],
 * or null when there are none.
 *
 * @param {LatLng[]} positions
 * @returns {[LatLng, LatLng] | null}
 */
export function getBounds(positions) {
  if (!positions.length) return null

  let south = Infinity
  let west = Infinity
  let north = -Infinity
  let east = -Infinity

  for (const [lat, lon] of positions) {
    south = Math.min(south, lat)
    north = Math.max(north, lat)
    west = Math.min(west, lon)
    east = Math.max(east, lon)
  }

  return [
    [south, west],
    [north, east],
  ]
}

/** @param {number} value @param {string} language */
function formatNumber(value, language) {
  return new Intl.NumberFormat(language, { maximumFractionDigits: 1 }).format(
    value,
  )
}

/**
 * Distance as "850 m" or "2.1 km" in the given language.
 * @param {number | null | undefined} meters
 * @param {import('i18next').TFunction} t
 * @param {string} language
 */
export function formatDistance(meters, t, language) {
  if (!isFiniteNumber(meters) || meters <= 0) return null
  if (meters < 1000) {
    return t('units.meters', {
      value: formatNumber(Math.round(meters), language),
    })
  }

  // Tenths matter on a walk; from 100 km on they are noise.
  const km =
    meters >= 100_000
      ? Math.round(meters / 1000)
      : Math.round(meters / 100) / 10
  return t('units.kilometers', { value: formatNumber(km, language) })
}

/**
 * Duration as "31 min" or "1 h 5 min" in the given language.
 * @param {number | null | undefined} minutes
 * @param {import('i18next').TFunction} t
 * @param {string} language
 */
export function formatDuration(minutes, t, language) {
  if (!isFiniteNumber(minutes) || minutes <= 0) return null

  const total = Math.round(minutes)
  if (total < 60) {
    return t('units.minutes', { value: formatNumber(total, language) })
  }

  const hours = Math.floor(total / 60)
  const rest = total % 60
  return rest === 0
    ? t('units.hours', { value: formatNumber(hours, language) })
    : t('units.hoursMinutes', {
        hours: formatNumber(hours, language),
        minutes: formatNumber(rest, language),
      })
}

/**
 * Line, statistics and status of the map for a travel mode.
 *
 * - Computed directions are always preferred.
 * - Walking falls back to the stored walking path of the catalog (or the
 *   approximate dashed line) while directions load or when they fail.
 * - Cycling and driving never fall back to another mode's path or to a
 *   straight line: only the stops are shown until a real route is available.
 *
 * @param {{ mode: string, directions: any, directionsError: any,
 *   isLoading: boolean, route: any, mappablePlaces: any[] }} input
 */
export function chooseModeView({
  mode,
  directions,
  directionsError,
  isLoading,
  route,
  mappablePlaces,
}) {
  const computed = sanitizePathCoordinates(directions?.coordinates)
  if (directions && computed.length >= 2) {
    return {
      line: { kind: 'path', positions: computed },
      distanceMeters: directions.distanceMeters,
      durationMinutes: directions.durationSeconds / 60,
      status: 'computed',
    }
  }

  const status = isLoading
    ? 'loading'
    : directionsError?.status === 404
      ? 'no-route'
      : directionsError
        ? 'unavailable'
        : 'loading'

  if (mode === 'walking') {
    const stats = getRouteStats(route, route?.path)
    return {
      line: choosePolyline(route?.path, mappablePlaces),
      ...stats,
      status,
    }
  }

  return {
    line: { kind: 'none', positions: [] },
    distanceMeters: null,
    durationMinutes: null,
    status,
  }
}

/**
 * Dashed "finish on foot" links from the point where a bike or car route
 * reaches the network to the place itself (straight line, labelled as such).
 *
 * @returns {{ placeId: number, positions: LatLng[], meters: number }[]}
 */
export function getFootLinks(directions, mappablePlaces) {
  if (!directions?.stops) return []
  const byId = new Map(mappablePlaces.map((place) => [place.id, place]))

  return directions.stops
    .filter((stop) => stop.finishOnFoot && byId.has(stop.placeId))
    .filter((stop) =>
      isValidLatLng(stop.accessPoint?.[0], stop.accessPoint?.[1]),
    )
    .map((stop) => {
      const place = byId.get(stop.placeId)
      return {
        placeId: stop.placeId,
        positions: [stop.accessPoint, [place.latitude, place.longitude]],
        meters: stop.walkingDistanceMeters,
      }
    })
}

/** Prefers the values of the walking path over the route-level estimates. */
export function getRouteStats(route, path) {
  return {
    distanceMeters: path?.distanceMeters ?? route?.distanceMeters ?? null,
    durationMinutes: path?.durationMinutes ?? route?.durationMinutes ?? null,
  }
}

/** Shortens text for popups without cutting words in the middle. */
export function truncateText(text, max = 140) {
  if (!text || text.length <= max) return text ?? ''
  const cut = text.slice(0, max)
  const lastSpace = cut.lastIndexOf(' ')
  return `${cut.slice(0, lastSpace > max * 0.6 ? lastSpace : max).trimEnd()}…`
}
