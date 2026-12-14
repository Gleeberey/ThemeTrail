// Interface languages. Russian is the original language of the catalogue and
// the fallback for every missing text.
export const LANGUAGES = [
  { code: 'ru', label: 'Русский' },
  { code: 'en', label: 'English' },
  { code: 'lt', label: 'Lietuvių' },
  { code: 'pl', label: 'Polski' },
  { code: 'de', label: 'Deutsch' },
  { code: 'it', label: 'Italiano' },
  { code: 'fr', label: 'Français' },
  { code: 'es', label: 'Español' },
]

export const DEFAULT_LANGUAGE = 'ru'

export const LANGUAGE_STORAGE_KEY = 'themetrail.language'

const SUPPORTED = new Set(LANGUAGES.map((language) => language.code))

/** @param {string | null | undefined} value */
export function normalizeLanguage(value) {
  const code = String(value ?? '')
    .trim()
    .toLowerCase()
    .split('-')[0]
  return SUPPORTED.has(code) ? code : null
}

/**
 * The saved choice wins; otherwise the first supported browser language;
 * otherwise Russian.
 *
 * @param {{ stored?: string | null, browser?: readonly string[] }} [sources]
 */
export function detectLanguage({ stored, browser = [] } = {}) {
  return (
    normalizeLanguage(stored) ??
    browser.map(normalizeLanguage).find(Boolean) ??
    DEFAULT_LANGUAGE
  )
}
