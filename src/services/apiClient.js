/**
 * Minimal HTTP client for the ThemeTrail API.
 *
 * The base URL comes from VITE_API_BASE_URL. An empty value means "same
 * origin" (the Vite dev proxy forwards /api to the backend in development).
 */

/**
 * @typedef {Object} ProblemDetails
 * @property {string} [title]
 * @property {number} [status]
 * @property {string} [message]
 * @property {string} [traceId]
 * @property {string} [correlationId]
 * @property {Record<string, string[]>} [errors] Validation errors by field.
 */

export const API_BASE_URL = (import.meta.env.VITE_API_BASE_URL ?? '').replace(
  /\/+$/,
  '',
)

// Language of the catalogue content. Russian is the API default, so it is not
// sent: requests stay identical to those of earlier versions.
let contentLanguage = 'ru'

/** @param {string} language */
export function setContentLanguage(language) {
  contentLanguage = language
}

export function getContentLanguage() {
  return contentLanguage
}

/** Adds ?lang= to an API path unless the language is Russian. */
export function withContentLanguage(path) {
  if (contentLanguage === 'ru') return path
  return `${path}${path.includes('?') ? '&' : '?'}lang=${encodeURIComponent(contentLanguage)}`
}

/** Error thrown for every failed API call. */
export class ApiError extends Error {
  /**
   * @param {string} message Human readable message.
   * @param {number} status HTTP status, or 0 for network failures.
   * @param {Partial<ProblemDetails>} [details]
   */
  constructor(message, status, details = {}) {
    super(message)
    this.name = 'ApiError'
    this.status = status
    this.errors = details.errors ?? {}
    this.traceId = details.traceId
    this.correlationId = details.correlationId
    // Machine-readable cause of some 404/422 answers (for example "start-too-far").
    this.reason = details.reason
    this.problem = details
  }
}

/** @param {unknown} error */
export function isAbortError(error) {
  return error instanceof Error && error.name === 'AbortError'
}

/**
 * Builds a query string, skipping empty values.
 * @param {Record<string, string | number | null | undefined>} [params]
 */
export function buildQuery(params = {}) {
  const search = new URLSearchParams()

  for (const [key, value] of Object.entries(params)) {
    if (value !== undefined && value !== null && value !== '') {
      search.set(key, String(value))
    }
  }

  const query = search.toString()
  return query ? `?${query}` : ''
}

/**
 * @param {Response} response
 * @returns {Promise<ApiError>}
 */
async function toApiError(response) {
  /** @type {ProblemDetails} */
  let details = {}

  try {
    const data = await response.json()
    if (data && typeof data === 'object') {
      details = data
    }
  } catch {
    // The response has no JSON body; fall back to the default message.
  }

  return new ApiError(
    details.message || details.title || 'Request failed',
    response.status,
    details,
  )
}

/**
 * Performs a JSON request. Rejects with ApiError (status 0 for network
 * failures) or with the native AbortError when the signal is aborted.
 *
 * @template T
 * @param {string} path Path starting with "/api".
 * @param {{ method?: string, body?: unknown, signal?: AbortSignal }} [options]
 * @returns {Promise<T>}
 */
export async function apiRequest(path, { method = 'GET', body, signal } = {}) {
  let response

  try {
    response = await fetch(`${API_BASE_URL}${withContentLanguage(path)}`, {
      method,
      signal,
      headers: {
        Accept: 'application/json',
        ...(body !== undefined && { 'Content-Type': 'application/json' }),
      },
      body: body !== undefined ? JSON.stringify(body) : undefined,
    })
  } catch (error) {
    if (isAbortError(error)) {
      throw error
    }

    throw new ApiError('Network request failed', 0)
  }

  if (!response.ok) {
    throw await toApiError(response)
  }

  try {
    return await response.json()
  } catch (error) {
    if (isAbortError(error)) {
      throw error
    }

    throw new ApiError('Invalid response body', response.status)
  }
}
