import { useEffect, useEffectEvent, useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import '../App.css'

import Header from '../components/Header'
import Footer from '../components/Footer'
import RouteFilters from '../components/RouteFilters'
import ErrorState from '../components/ErrorState'
import LoadingState from '../components/LoadingState'
import { useApiQuery } from '../hooks/useApiQuery'
import { getRoutes, getThemes } from '../services/routeService'
import { useRoutePreferencesStore } from '../store/routePreferencesStore'

const SEARCH_DEBOUNCE_MS = 300
const SORT_VALUES = ['id', 'title', 'title-desc']

function RoutesPage() {
  const [searchParams, setSearchParams] = useSearchParams()

  const cityId = useRoutePreferencesStore((state) => state.cityId)
  const citiesStatus = useRoutePreferencesStore((state) => state.citiesStatus)

  const urlSearch = searchParams.get('q') ?? ''
  const themeId = searchParams.get('theme') ?? ''
  const sortParam = searchParams.get('sort')
  const sortOrder = SORT_VALUES.includes(sortParam) ? sortParam : 'id'

  // The input updates immediately; the URL (and the request) follows later.
  const [searchInput, setSearchInput] = useState(urlSearch)

  function updateParams(changes) {
    setSearchParams(
      (previous) => {
        const next = new URLSearchParams(previous)

        for (const [key, value] of Object.entries(changes)) {
          if (value) {
            next.set(key, value)
          } else {
            next.delete(key)
          }
        }

        return next
      },
      { replace: true },
    )
  }

  const commitSearch = useEffectEvent((value) => updateParams({ q: value }))

  useEffect(() => {
    if (searchInput.trim() === urlSearch.trim()) {
      return
    }

    const timer = setTimeout(() => {
      commitSearch(searchInput.trim())
    }, SEARCH_DEBOUNCE_MS)

    return () => clearTimeout(timer)
  }, [searchInput, urlSearch])

  const themesQuery = useApiQuery('themes', (signal) => getThemes({ signal }))

  const routesKey = JSON.stringify([cityId, themeId, urlSearch, sortOrder])
  const routesQuery = useApiQuery(routesKey, (signal) =>
    cityId === null
      ? Promise.resolve(null)
      : getRoutes(
          {
            cityId,
            themeId: themeId ? Number(themeId) : undefined,
            search: urlSearch,
            sort: sortOrder,
          },
          { signal },
        ),
  )

  const routes = routesQuery.data
  const hasFilters = Boolean(urlSearch || themeId)
  const isLoading =
    routesQuery.isLoading ||
    (cityId === null && citiesStatus !== 'error' && citiesStatus !== 'loaded')

  return (
    <div className="app">
      <Header />

      <main className="container" id="main" tabIndex={-1}>
        <section className="route-section">
          <div className="route-header">
            <div>
              <span className="route-label">THEMETRAIL ROUTES</span>

              <h1 className="page-title">Тематические маршруты</h1>

              <p>Найдите маршрут по интересующей теме и откройте его точки.</p>
            </div>
          </div>

          <RouteFilters
            searchQuery={searchInput}
            onSearchChange={setSearchInput}
            sortOrder={sortOrder}
            onSortChange={(value) =>
              updateParams({ sort: value === 'id' ? '' : value })
            }
            themes={themesQuery.data ?? []}
            themeId={themeId}
            onThemeChange={(value) => updateParams({ theme: value })}
          />

          {isLoading && <LoadingState>Загрузка маршрутов...</LoadingState>}

          {!isLoading && routesQuery.error && (
            <ErrorState
              error={routesQuery.error}
              notFoundMessage="Маршруты не найдены."
              onRetry={routesQuery.reload}
            />
          )}

          {!isLoading && !routesQuery.error && cityId === null && (
            <ErrorState
              error={{ status: 0 }}
              onRetry={() =>
                useRoutePreferencesStore.getState().loadCities({ force: true })
              }
            />
          )}

          {!isLoading && !routesQuery.error && routes?.length === 0 && (
            <div className="empty-state" role="status">
              {hasFilters
                ? 'По вашему запросу маршруты не найдены.'
                : 'Маршруты пока не найдены.'}
            </div>
          )}

          {!isLoading && !routesQuery.error && routes?.length > 0 && (
            <ul className="themes-grid route-list" aria-label="Маршруты">
              {routes.map((route) => (
                <li key={route.id}>
                  <Link to={`/routes/${route.id}`} className="theme-card">
                    <div className="theme-content">
                      <h2 className="route-card-title">{route.title}</h2>

                      <p>{route.description}</p>

                      <div className="theme-status">
                        {route.places.length} мест
                        {route.durationMinutes
                          ? ` · ${route.durationMinutes} мин`
                          : ''}
                      </div>
                    </div>
                  </Link>
                </li>
              ))}
            </ul>
          )}
        </section>
      </main>

      <Footer />
    </div>
  )
}

export default RoutesPage
