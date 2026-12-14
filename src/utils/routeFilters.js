/**
 * Catalogue range filters (distance, duration). Values are readable URL
 * tokens ("2-4", "6-"); bounds are in kilometres / minutes. A range matches
 * `min < value <= max` (the first range also accepts 0); a route without the
 * value matches no range, only "any".
 */

export const DISTANCE_RANGES = [
  { value: '0-2', min: 0, max: 2, labelKey: 'routes.distanceOptions.upTo2' },
  { value: '2-4', min: 2, max: 4, labelKey: 'routes.distanceOptions.from2to4' },
  { value: '4-6', min: 4, max: 6, labelKey: 'routes.distanceOptions.from4to6' },
  {
    value: '6-',
    min: 6,
    max: Infinity,
    labelKey: 'routes.distanceOptions.over6',
  },
]

export const DURATION_RANGES = [
  { value: '0-45', min: 0, max: 45, labelKey: 'routes.durationOptions.upTo45' },
  {
    value: '45-90',
    min: 45,
    max: 90,
    labelKey: 'routes.durationOptions.from45to90',
  },
  {
    value: '90-',
    min: 90,
    max: Infinity,
    labelKey: 'routes.durationOptions.over90',
  },
]

/** The known range for a URL value, or null (unknown values mean "any"). */
export function findRange(ranges, value) {
  return ranges.find((range) => range.value === value) ?? null
}

function inRange(range, value) {
  if (typeof value !== 'number' || !Number.isFinite(value)) return false
  return (
    (value > range.min || (range.min === 0 && value >= 0)) && value <= range.max
  )
}

/**
 * @param {{ distanceMeters?: number | null, durationMinutes?: number | null }[]} routes
 * @param {{ distance?: string, duration?: string }} filters URL values
 */
export function filterRoutesByRanges(routes, { distance, duration }) {
  const distanceRange = findRange(DISTANCE_RANGES, distance)
  const durationRange = findRange(DURATION_RANGES, duration)

  return routes.filter(
    (route) =>
      (!distanceRange ||
        (typeof route.distanceMeters === 'number' &&
          inRange(distanceRange, route.distanceMeters / 1000))) &&
      (!durationRange || inRange(durationRange, route.durationMinutes)),
  )
}
