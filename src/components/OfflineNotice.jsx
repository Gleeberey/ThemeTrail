import { useSyncExternalStore } from 'react'
import { useTranslation } from 'react-i18next'

function subscribe(callback) {
  window.addEventListener('online', callback)
  window.addEventListener('offline', callback)
  return () => {
    window.removeEventListener('online', callback)
    window.removeEventListener('offline', callback)
  }
}

const getOnline = () => navigator.onLine
const getServerOnline = () => true

// Shown while the browser reports no network: pages and routes opened before
// stay readable from the offline cache, live features need the connection.
function OfflineNotice() {
  const { t } = useTranslation()
  const online = useSyncExternalStore(subscribe, getOnline, getServerOnline)

  if (online) return null

  return (
    <div className="offline-notice" role="status">
      {t('offline.notice')}
    </div>
  )
}

export default OfflineNotice
