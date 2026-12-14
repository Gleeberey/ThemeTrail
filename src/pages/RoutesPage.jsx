import { useEffect, useEffectEvent, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { useSearchParams } from 'react-router-dom'
import '../App.css'

import Header from '../components/Header'
import Footer from '../components/Footer'
import RouteFilters from '../components/RouteFilters'
import ErrorState from '../components/ErrorState'
import LoadingState from '../components/LoadingState'
import { useApiQuery } from '../hooks/useApiQuery'
import { getRoutes, getThemes } from '../services/routeService'
import { useRoutePreferencesStore } from '../store/routePreferencesStore'
import FavoriteButton from '../components/FavoriteButton'
import RouteCard from '../components/RouteCard'
import { useFavoritesStore } from '../store/favoritesStore'
import {
  DISTANCE_RANGES,
  DURATION_RANGES,
  filterRoutesByRanges,
  findRange,
} from '../utils/routeFilters'

const SEARCH_DEBOUNCE_MS = 300
const SORT_VALUES = ['id', 'title', 'title-desc']

function RoutesPage() {
  const { t } = useTranslation()
  const [searchParams, setSearchParams] = useSearchParams()

  const cityId = useRoutePreferencesStore((state) => state.cityId)
  const citiesStatus = useRoutePreferencesStore((state) => state.citiesStatus)

  const urlSearch = searchParams.get('q') ?? ''
  const themeId = searchParams.get('theme') ?? ''
  const sortParam = searchParams.get('sort')
  const sortOrder = SORT_VALUES.includes(sortParam) ? sortParam : 'id'
  const onlyFavorites = searchParams.get('favorites') === '1'
  // Unknown values in a hand-edited URL mean "any".
  const distance = findRange(DISTANCE_RANGES, searchParams.get('distance'))
    ? searchParams.get('distance')
    : ''
  const duration = findRange(DURATION_RANGES, searchParams.get('duration'))
    ? searchParams.get('duration')
    : ''
  const favoriteIds = useFavoritesStore((state) => state.routeIds)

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

  function resetFilters() {
    setSearchInput('')
    updateParams({
      q: '',
      theme: '',
      distance: '',
      duration: '',
      favorites: '',
    })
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
    ? filterRoutesByRanges(
        onlyFavorites
          ? routesQuery.data.filter((route) => favoriteIds.includes(route.id))
          : routesQuery.data,
        { distance, duration },
      )
    : routesQuery.data
  const hasFilters = Boolean(urlSearch || themeId || distance || duration)
  const hasAnyFilter = hasFilters || onlyFavorites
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

              <h1 className="page-title">{t('routes.title')}</h1>

              <p>{t('routes.subtitle')}</p>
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
            onlyFavorites={onlyFavorites}
            onFavoritesChange={(value) =>
              updateParams({ favorites: value ? '1' : '' })
            }
            distance={distance}
            onDistanceChange={(value) => updateParams({ distance: value })}
            duration={duration}
            onDurationChange={(value) => updateParams({ duration: value })}
            onReset={hasAnyFilter ? resetFilters : undefined}
          />

          <p className="route-count" role="status">
            {!isLoading && !routesQuery.error && routes?.length > 0
              ? t('routes.found', { count: routes.length })
              : ''}
          </p>

          {isLoading && <LoadingState>{t('routes.loading')}</LoadingState>}

          {!isLoading && routesQuery.error && (
            <ErrorState
              error={routesQuery.error}
              notFoundMessage={t('routes.notFound')}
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
              {onlyFavorites && !hasFilters
                ? t('routes.noFavorites')
                : hasFilters
                  ? t('routes.noMatch')
                  : t('routes.empty')}
            </div>
          )}

          {!isLoading && !routesQuery.error && routes?.length > 0 && (
            <ul
              className="themes-grid route-list"
              aria-label={t('routes.listLabel')}
            >
              {routes.map((route) => (
                <RouteCard
                  key={route.id}
                  route={route}
                  action={
                    <FavoriteButton routeId={route.id} title={route.title} />
                  }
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

export default RoutesPage
