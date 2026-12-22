import { useTranslation } from 'react-i18next'

import { formatDistance, formatDuration } from '../utils/routeMap'

/** Translation helpers bound to the current interface language. */
export function useFormatters() {
  const { t, i18n } = useTranslation()
  const language = i18n.resolvedLanguage ?? i18n.language

  return {
    t,
    language,
    distance: (meters) => formatDistance(meters, t, language),
    duration: (minutes) => formatDuration(minutes, t, language),
    /** Calendar date of an ISO timestamp in the interface language; null when absent or invalid. */
    date: (iso) => {
      if (!iso) return null
      const value = new Date(iso)
      if (Number.isNaN(value.getTime())) return null
      return new Intl.DateTimeFormat(language, { dateStyle: 'long' }).format(
        value,
      )
    },
  }
}
