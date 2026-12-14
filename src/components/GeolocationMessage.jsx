import { useTranslation } from 'react-i18next'

const MESSAGES = {
  locating: 'geo.locating',
  denied: 'geo.denied',
  unavailable: 'geo.unavailable',
  timeout: 'geo.timeout',
  unsupported: 'geo.unsupported',
}

/** Status line for a geolocation request; renders nothing when all is well. */
function GeolocationMessage({ status }) {
  const { t } = useTranslation()
  const key = MESSAGES[status]
  if (!key) return null

  const isError = status !== 'locating'
  return (
    <p
      className={`route-map-note${isError ? ' route-map-note-warning' : ''}`}
      role="status"
    >
      {t(key)}
    </p>
  )
}

export default GeolocationMessage
