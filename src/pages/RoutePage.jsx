import { lazy, Suspense, useMemo, useRef, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import '../App.css'
import Header from '../components/Header'
import Footer from '../components/Footer'
import RoutePlaceItem from '../components/RoutePlaceItem'
import ErrorState from '../components/ErrorState'
import LoadingState from '../components/LoadingState'
import Icon from '../components/Icon'
import { useApiQuery } from '../hooks/useApiQuery'
import { getRoute } from '../services/routeService'
import {
  choosePolyline,
  formatDistance,
  formatDuration,
  getMappablePlaces,
  getRouteStats,
  orderPlaces,
} from '../utils/routeMap'

import WeatherWidget from '../components/WeatherWidget'
import { getCityNameForms } from '../utils/cityNames'

// Leaflet and its CSS are loaded only when a route with coordinates is opened.
const RouteMap = lazy(() => import('../components/RouteMap'))

function prefersReducedMotion() {
  return window.matchMedia?.('(prefers-reduced-motion: reduce)').matches
}

function RoutePage() {
  const { routeId } = useParams()

  const {
    data: route,
    error,
    isLoading,
    reload,
  } = useApiQuery(`route:${routeId}`, (signal) => getRoute(routeId, { signal }))

  const [selectedId, setSelectedId] = useState(null)
  const itemRefs = useRef(new Map())

  const places = useMemo(() => orderPlaces(route?.places), [route])
  const mappablePlaces = useMemo(() => getMappablePlaces(places), [places])
  const path = route?.path ?? null
  const line = useMemo(
    () => choosePolyline(path, mappablePlaces),
    [path, mappablePlaces],
  )
  const { distanceMeters, durationMinutes } = getRouteStats(route, path)
  const distance = formatDistance(distanceMeters)
  const duration = formatDuration(durationMinutes)

  // A marker was clicked: highlight its list item and bring it into view.
  const handleMapSelect = (id) => {
    setSelectedId(id)
    if (id != null) {
      itemRefs.current.get(id)?.scrollIntoView?.({
        block: 'nearest',
        behavior: prefersReducedMotion() ? 'auto' : 'smooth',
      })
    }
  }

  return (
    <div className="app">
      <Header />

      <main className="container" id="main" tabIndex={-1}>
        <section className="route-section">
          {isLoading && <LoadingState>Загрузка маршрута...</LoadingState>}

          {!isLoading && error && (
            <ErrorState
              error={error}
              notFoundMessage="Маршрут не найден."
              onRetry={reload}
              backTo={{ to: '/routes', label: 'Вернуться к маршрутам' }}
            />
          )}

          {!isLoading && !error && route && (
            <>
              <div className="route-header">
                <div>
                  <span className="route-label">ТЕМАТИЧЕСКИЙ МАРШРУТ</span>

                  <h1>{route.title}</h1>

                  <p>{route.description}</p>

                  <div className="route-meta">
                    <span>{route.cityName}</span>
                    <span>{places.length} мест</span>
                    {distance && <span>{distance}</span>}
                    {duration && <span>{duration}</span>}
                  </div>
                </div>

                <span className="walking-pill">
                  <Icon name="walk" />
                  Пешком
                </span>
              </div>

              {places.length > 0 ? (
                <div className="route-layout">
                  <div className="route-map-column">
                    {mappablePlaces.length > 0 ? (
                      <>
                        <Suspense
                          fallback={
                            <LoadingState>Загрузка карты...</LoadingState>
                          }
                        >
                          <RouteMap
                            places={mappablePlaces}
                            line={line}
                            selectedId={selectedId}
                            onSelect={handleMapSelect}
                          />
                        </Suspense>

                        {line.kind === 'path' && (
                          <p className="route-map-note">
                            Пешеходный маршрут.{' '}
                            {path.attribution ||
                              'Маршрут: OSRM, данные © OpenStreetMap contributors'}
                          </p>
                        )}
                        {line.kind === 'approximate' && (
                          <p className="route-map-note">
                            Пунктир — приблизительная прямая между точками, а не
                            реальный пешеходный путь.
                          </p>
                        )}
                      </>
                    ) : (
                      <div className="empty-state">
                        У мест этого маршрута нет координат, поэтому карта
                        недоступна.
                      </div>
                    )}

                    <WeatherWidget
                      cityId={route.cityId}
                      cityName={
                        getCityNameForms(route.cityName)?.nominative ??
                        route.cityName
                      }
                      hours={4}
                      compact
                    />
                  </div>

                  <ol className="route-stops" aria-label="Места маршрута">
                    {places.map((place) => (
                      <RoutePlaceItem
                        key={place.id}
                        ref={(element) => {
                          if (element) itemRefs.current.set(place.id, element)
                          else itemRefs.current.delete(place.id)
                        }}
                        place={place}
                        selected={place.id === selectedId}
                        onSelect={setSelectedId}
                      />
                    ))}
                  </ol>
                </div>
              ) : (
                <div className="empty-state">
                  В этом маршруте пока нет мест.
                </div>
              )}

              <div style={{ marginTop: '32px' }}>
                <Link to="/routes" className="hero-button">
                  Все маршруты
                </Link>
              </div>
            </>
          )}
        </section>
      </main>

      <Footer />
    </div>
  )
}

export default RoutePage
