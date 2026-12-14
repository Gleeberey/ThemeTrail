/** Travel modes supported by the directions API, in display order. */
export const TRAVEL_MODES = [
  { id: 'walking', icon: 'walk', labelKey: 'travelMode.walking' },
  { id: 'cycling', icon: 'bike', labelKey: 'travelMode.cycling' },
  { id: 'driving', icon: 'car', labelKey: 'travelMode.driving' },
]

export const DEFAULT_TRAVEL_MODE = 'walking'

/**
 * Returns a supported mode, or walking (the default) for anything else.
 * @param {unknown} value
 * @returns {string}
 */
export function normalizeTravelMode(value) {
  return TRAVEL_MODES.some((mode) => mode.id === value)
    ? /** @type {string} */ (value)
    : DEFAULT_TRAVEL_MODE
}
