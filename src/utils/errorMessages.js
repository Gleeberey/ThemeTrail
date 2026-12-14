/**
 * Maps an API error to a user-facing message in the current language.
 * @param {{ status?: number, message?: string }} error
 * @param {import('i18next').TFunction} t
 * @param {string} [notFoundMessage] Already translated message for a 404.
 */
export function getErrorMessage(error, t, notFoundMessage) {
  switch (error?.status) {
    case 400:
      return t('errors.badRequest')
    case 401:
      return t('errors.unauthorized')
    case 403:
      return t('errors.forbidden')
    case 404:
      return notFoundMessage ?? t('errors.notFound')
    case 0:
      return t('errors.network')
    default:
      return error?.status >= 500 ? t('errors.server') : t('errors.generic')
  }
}

/** Whether retrying the request can help (network failure or server error). */
export function isRetryable(error) {
  return error?.status === 0 || error?.status >= 500
}

const FIELDS = [
  'cityid',
  'preferredthemeids',
  'limit',
  'search',
  'sort',
  'themeid',
]

/**
 * Converts the `errors` object of a 400 Problem Details response into unique
 * messages in the current language. Unknown fields fall back to a generic
 * message.
 * @param {Record<string, string[]>} [errors]
 * @param {import('i18next').TFunction} t
 * @returns {string[]}
 */
export function getValidationMessages(errors = {}, t) {
  const messages = Object.keys(errors).map((field) => {
    const key = field.toLowerCase()
    return FIELDS.includes(key)
      ? t(`errors.fields.${key}`)
      : t('errors.badRequest')
  })

  return [...new Set(messages)]
}
