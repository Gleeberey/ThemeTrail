const EARTH_RADIUS_METERS = 6371008.8

/** The map is fitted to the user only when this close to the route. */
export const NEAR_ROUTE_METERS = 50000
/** Beyond this the nearest catalogue city is reported as far away. */
export const FAR_CITY_METERS = 300000

const toRadians = (degrees) => (degrees * Math.PI) / 180

/** Great-circle (haversine) distance between two points, in meters. */
export function haversineDistance(lat1, lon1, lat2, lon2) {
  const dLat = toRadians(lat2 - lat1)
  const dLon = toRadians(lon2 - lon1)
  const a =
    Math.sin(dLat / 2) ** 2 +
    Math.cos(toRadians(lat1)) *
      Math.cos(toRadians(lat2)) *
      Math.sin(dLon / 2) ** 2
  return 2 * EARTH_RADIUS_METERS * Math.asin(Math.min(1, Math.sqrt(a)))
}

function nearestOf(position, items) {
  if (!position) return null
  let best = null
  for (const item of items ?? []) {
    if (
      typeof item?.latitude !== 'number' ||
      typeof item?.longitude !== 'number'
    ) {
      continue
    }
    const distance = haversineDistance(
      position.lat,
      position.lon,
      item.latitude,
      item.longitude,
    )
    if (!best || distance < best.distance) best = { item, distance }
  }
  return best
}

/**
 * Nearest place (with latitude/longitude) to a position.
 * @returns {{ place: object, distance: number } | null} distance in meters
 */
export function nearestPlace(position, places) {
  const best = nearestOf(position, places)
  return best && { place: best.item, distance: best.distance }
}

/**
 * Nearest city to a position; cities without coordinates are skipped.
 * @returns {{ city: object, distance: number } | null} distance in meters
 */
export function nearestCity(position, cities) {
  const best = nearestOf(position, cities)
  return best && { city: best.item, distance: best.distance }
}
