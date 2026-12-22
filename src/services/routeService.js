import { apiRequest, buildQuery } from './apiClient'

/**
 * @typedef {Object} City
 * @property {number} id
 * @property {string} name
 * @property {string} countryCode
 */

/**
 * @typedef {Object} Theme
 * @property {number} id
 * @property {string} slug
 * @property {string} name
 * @property {string} description
 * @property {string} icon
 */

/**
 * @typedef {Object} Place
 * @property {number} id
 * @property {string} name
 * @property {string} description
 * @property {string} address
 * @property {string | null} imageUrl
 * @property {string | null} imageAlt
 * @property {number | null} latitude
 * @property {number | null} longitude
 * @property {number} visitOrder
 */

/**
 * @typedef {Object} Route
 * @property {number} id
 * @property {number} cityId
 * @property {string} cityName
 * @property {number} themeId
 * @property {string} themeSlug
 * @property {string} slug
 * @property {string} title
 * @property {string} subtitle
 * @property {string} description
 * @property {string} icon
 * @property {string | null} imageUrl
 * @property {number | null} durationMinutes
 * @property {Place[]} places
 */

/**
 * @typedef {Object} Recommendation
 * @property {number} preferenceRank
 * @property {Route} route
 */

/**
 * @typedef {Object} RequestOptions
 * @property {AbortSignal} [signal] Cancels the request when aborted.
 */

/**
 * @param {RequestOptions} [options]
 * @returns {Promise<City[]>}
 */
export function getCities({ signal } = {}) {
  return apiRequest('/api/cities', { signal })
}

/**
 * @param {RequestOptions} [options]
 * @returns {Promise<Theme[]>}
 */
export function getThemes({ signal } = {}) {
  return apiRequest('/api/themes', { signal })
}

/**
 * @param {{ cityId?: number, themeId?: number, search?: string,
 *   sort?: 'id' | 'title' | 'title-desc' }} [filters]
 * @param {RequestOptions} [options]
 * @returns {Promise<Route[]>}
 */
export function getRoutes(
  { cityId, themeId, search, sort } = {},
  { signal } = {},
) {
  const query = buildQuery({ cityId, themeId, search: search?.trim(), sort })
  return apiRequest(`/api/routes${query}`, { signal })
}

/**
 * @param {number | string} id
 * @param {RequestOptions} [options]
 * @returns {Promise<Route>}
 */
export function getRoute(id, { signal } = {}) {
  return apiRequest(`/api/routes/${encodeURIComponent(id)}`, { signal })
}

/**
 * Route through the stops of a catalog route for one travel mode
 * (FOSSGIS OSRM profile of that mode). Rejects with an ApiError: 404 when no
 * route exists for the mode, 503 when the routing provider is unavailable.
 * @param {number | string} id
 * @param {'walking' | 'cycling' | 'driving'} mode
 * @param {RequestOptions} [options]
 */
export function getDirections(id, mode, { signal } = {}) {
  return apiRequest(
    `/api/routes/${encodeURIComponent(id)}/directions${buildQuery({ mode })}`,
    { signal },
  )
}

/**
 * Route through places in the given order (custom route builder). Rejects
 * with an ApiError: 400 invalid ids or mode, 404 unknown place or no route,
 * 422 places of different cities or without coordinates, 503 provider down.
 * @param {number[]} ids 2 to 12 distinct place ids, in visiting order.
 * @param {'walking' | 'cycling' | 'driving'} mode
 * @param {RequestOptions} [options]
 */
export function getPlacesDirections(ids, mode, { signal } = {}) {
  return apiRequest(
    `/api/places/directions${buildQuery({ ids: ids.join(','), mode })}`,
    { signal },
  )
}

/**
 * Places of a city, in the interface language.
 * @param {number} cityId
 * @param {RequestOptions} [options]
 * @returns {Promise<Array<Place & { cityId: number, cityName: string }>>}
 */
export function getPlaces(cityId, { signal } = {}) {
  return apiRequest(`/api/places${buildQuery({ cityId })}`, { signal })
}

/**
 * One place with its city. Rejects with an ApiError (404) when unknown.
 * @param {number | string} id
 * @param {RequestOptions} [options]
 * @returns {Promise<Place & { cityId: number, cityName: string }>}
 */
export function getPlace(id, { signal } = {}) {
  return apiRequest(`/api/places/${encodeURIComponent(id)}`, { signal })
}

/**
 * Current weather and hourly forecast of a city (data by Open-Meteo.com).
 * Rejects with an ApiError (status 503) when the provider is unavailable.
 * @param {number} cityId
 * @param {RequestOptions} [options]
 */
export function getWeather(cityId, { signal } = {}) {
  return apiRequest(`/api/weather${buildQuery({ cityId })}`, { signal })
}

/**
 * Plans a walk from a start point within a time budget (POST, so the start is
 * not part of any URL). Rejects with an ApiError: 400 invalid input, 404
 * (reason no-places), 422 (reason start-too-far or budget-too-short).
 * @param {{ cityId: number, themeId: number, durationMinutes: number,
 *   start: { latitude: number, longitude: number } }} request
 * @param {RequestOptions} [options]
 */
export function planRoute(
  { cityId, themeId, durationMinutes, start },
  { signal } = {},
) {
  return apiRequest('/api/routes/plan', {
    method: 'POST',
    body: {
      cityId,
      themeId,
      durationMinutes,
      start: { latitude: start.latitude, longitude: start.longitude },
    },
    signal,
  })
}

/**
 * @param {{ cityId: number, preferredThemeIds: number[], limit?: number }} request
 * @param {RequestOptions} [options]
 * @returns {Promise<Recommendation[]>}
 */
export function getRecommendations(
  { cityId, preferredThemeIds, limit = 5 },
  { signal } = {},
) {
  return apiRequest('/api/routes/recommendations', {
    method: 'POST',
    body: { cityId, preferredThemeIds, limit },
    signal,
  })
}
