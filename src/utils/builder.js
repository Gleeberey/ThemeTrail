import { MAX_STOPS } from '../store/customRoutesStore'
import { normalizeTravelMode } from './travelModes'

/**
 * Distinct positive place ids of a `places=12,5,40` query value, in order.
 * Anything that is not a plain positive integer is ignored; at most 12 are kept.
 * @param {string | null | undefined} value
 * @returns {number[]}
 */
export function parsePlaceIds(value) {
  if (!value) return []

  const ids = value
    .split(',')
    .map((part) => part.trim())
    .filter((part) => /^\d{1,9}$/.test(part))
    .map(Number)
    .filter((id) => id > 0)

  return [...new Set(ids)].slice(0, MAX_STOPS)
}

/**
 * Builder URL (path and query) of an ordered list of places.
 * @param {number[]} ids
 * @param {string} mode
 */
export function buildBuilderPath(ids, mode) {
  return ids.length === 0
    ? '/builder'
    : `/builder?places=${ids.join(',')}&mode=${normalizeTravelMode(mode)}`
}
