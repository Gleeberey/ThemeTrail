import { useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router-dom'
import '../App.css'

import ErrorState from '../components/ErrorState'
import Footer from '../components/Footer'
import Header from '../components/Header'
import LoadingState from '../components/LoadingState'
import RouteCard from '../components/RouteCard'
import { useApiQuery } from '../hooks/useApiQuery'
import { getRoute } from '../services/routeService'
import { useFavoritesStore } from '../store/favoritesStore'

function FavoriteItem({ routeId, onRemoved }) {
  const { t } = useTranslation()
  const remove = useFavoritesStore((state) => state.remove)
  const {
    data: route,
    error,
    isLoading,
    reload,
  } = useApiQuery(`route:${routeId}`, (signal) => getRoute(routeId, { signal }))

  if (isLoading) {
    return (
      <li className="route-list-item">
        <LoadingState>{t('route.loading')}</LoadingState>
      </li>
    )
  }

  if (error) {
    if (error.status === 404) {
      return (
        <li className="route-list-item favorite-missing">
          <p>{t('favorites.unavailable')}</p>
          <button
            type="button"
            className="hero-button"
            onClick={() => {
              remove(routeId)
              onRemoved(t('favorites.removedUnavailable'))
            }}
          >
            {t('favorites.removeUnavailable')}
          </button>
        </li>
      )
    }

    return (
      <li className="route-list-item">
        <ErrorState error={error} onRetry={reload} />
      </li>
    )
  }

  return (
    <RouteCard
      route={route}
      action={
        <button
          type="button"
          className="favorite-button is-active"
          aria-label={t('favorites.remove', { title: route.title })}
          onClick={() => {
            remove(routeId)
            onRemoved(t('favorites.removed', { title: route.title }))
          }}
        >
          <svg
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            strokeWidth="1.5"
            strokeLinecap="round"
            aria-hidden="true"
          >
            <path d="M6 6l12 12M18 6 6 18" />
          </svg>
        </button>
      }
    />
  )
}

function FavoritesPage() {
  const { t } = useTranslation()
  const routeIds = useFavoritesStore((state) => state.routeIds)
  const clear = useFavoritesStore((state) => state.clear)
  const [confirming, setConfirming] = useState(false)
  const [announcement, setAnnouncement] = useState('')

  return (
    <div className="app">
      <Header />

      <main className="container" id="main" tabIndex={-1}>
        <section className="route-section">
          <div className="route-header">
            <div>
              <span className="route-label">{t('favorites.label')}</span>

              <h1 className="page-title">{t('favorites.title')}</h1>

              {routeIds.length > 0 && (
                <p>{t('favorites.count', { count: routeIds.length })}</p>
              )}
            </div>

            {routeIds.length > 0 && !confirming && (
              <button
                type="button"
                className="locate-button"
                onClick={() => setConfirming(true)}
              >
                {t('favorites.clearAll')}
              </button>
            )}
          </div>

          {confirming && routeIds.length > 0 && (
            <div
              className="favorites-confirm"
              role="alertdialog"
              aria-labelledby="favoritesConfirmText"
            >
              <p id="favoritesConfirmText">
                {t('favorites.clearConfirm', { count: routeIds.length })}
              </p>

              <div className="error-actions">
                <button
                  type="button"
                  className="hero-button"
                  onClick={() => {
                    clear()
                    setConfirming(false)
                    setAnnouncement(t('favorites.cleared'))
                  }}
                >
                  {t('favorites.clearYes')}
                </button>

                <button
                  type="button"
                  className="locate-button"
                  onClick={() => setConfirming(false)}
                >
                  {t('favorites.clearNo')}
                </button>
              </div>
            </div>
          )}

          <p className="visually-hidden" role="status" aria-live="polite">
            {announcement}
          </p>

          {routeIds.length === 0 && (
            <div className="empty-state">
              <p>{t('favorites.empty')}</p>

              <Link to="/routes" className="hero-button">
                {t('favorites.browse')}
              </Link>
            </div>
          )}

          {routeIds.length > 0 && (
            <ul
              className="themes-grid route-list"
              aria-label={t('favorites.listLabel')}
            >
              {routeIds.map((id) => (
                <FavoriteItem
                  key={id}
                  routeId={id}
                  onRemoved={setAnnouncement}
                />
              ))}
            </ul>
          )}
        </section>
      </main>

      <Footer />
    </div>
  )
}

export default FavoritesPage
