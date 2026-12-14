import { lazy, Suspense, useMemo, useRef, useState } from 'react'
import { Link, useParams, useSearchParams } from 'react-router-dom'
import '../App.css'
import Header from '../components/Header'
import Footer from '../components/Footer'
import RoutePlaceItem from '../components/RoutePlaceItem'
import ErrorState from '../components/ErrorState'
import LoadingState from '../components/LoadingState'
import TravelModeSwitch from '../components/TravelModeSwitch'
import { useApiQuery } from '../hooks/useApiQuery'
import { getDirections, getRoute } from '../services/routeService'
import {
  chooseModeView,
  formatDistance,
  formatDuration,
  getFootLinks,
  getMappablePlaces,
  orderPlaces,
} from '../utils/routeMap'
import { normalizeTravelMode } from '../utils/travelModes'

import WeatherWidget from '../components/WeatherWidget'
import { getCityNameForms } from '../utils/cityNames'

// Leaflet and its CSS are loaded only when a route with coordinates is opened.
const RouteMap = lazy(() => import('../components/RouteMap'))

function prefersReducedMotion() {
  return window.matchMedia?.('(prefers-reduced-motion: reduce)').matches
}

const MODE_NAMES = {
  walking: 'Пешеходный маршрут',
  cycling: 'Велосипедный маршрут',
  driving: 'Автомобильный маршрут',
}

/** Status line under the map: what is drawn, its source and its limits. */
function RouteModeNote({ mode, view, directions, route, footLinks, onRetry }) {
  if (view.status === 'computed') {
    return (
      <p className="route-map-note" role="status">
        {MODE_NAMES[mode]}.{' '}
        {mode === 'driving' &&
          'Время — оценка профиля маршрутизации без учёта пробок. '}
        {footLinks.length > 0 &&
          'Пунктиром показаны участки, которые нужно пройти пешком (по прямой). '}
        {directions.attribution}
      </p>
    )
  }

  if (view.status === 'loading') {
    return (
      <p className="route-map-note" role="status">
        Расчёт маршрута…
      </p>
    )
  }

  if (mode === 'walking') {
    // The stored walking path of the catalog is shown instead.
    return route?.path ? (
      <p className="route-map-note" role="status">
        {MODE_NAMES.walking}. {route.path.attribution}
      </p>
    ) : null
  }

  return (
    <p className="route-map-note route-map-note-warning" role="status">
      {view.status === 'no-route'
        ? `${MODE_NAMES[mode]} между этими местами не найден: часть из них недоступна для этого способа передвижения. На карте показаны только точки.`
        : 'Не удалось рассчитать маршрут: сервис маршрутизации временно недоступен. На карте показаны только точки.'}{' '}
      {view.status === 'unavailable' && (
        <button type="button" className="link-button" onClick={onRetry}>
          Повторить
        </button>
      )}
    </p>
  )
}

function RoutePage() {
  const { routeId } = useParams()
  const [searchParams, setSearchParams] = useSearchParams()
  const urlMode = normalizeTravelMode(searchParams.get('mode'))
  // Local state answers a click at once; the URL (shareable, back/forward)
  // follows. React Router applies navigations in a transition, so reading
  // the mode only from the URL would briefly show the previous option.
  const [modeState, setModeState] = useState({ url: urlMode, mode: urlMode })
  if (modeState.url !== urlMode) {
    // The URL changed (back/forward or a link): it wins over the local choice.
    setModeState({ url: urlMode, mode: urlMode })
  }
  const mode = modeState.mode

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
  // Directions of the selected mode; a stale request is aborted when the
  // route or the mode changes, so a fast switch never shows an older answer.
  const directionsQuery = useApiQuery(
    `directions:${routeId}:${mode}`,
    (signal) => getDirections(routeId, mode, { signal }),
  )
  const directions = directionsQuery.data
  const view = useMemo(
    () =>
      chooseModeView({
        mode,
        directions,
        directionsError: directionsQuery.error,
        isLoading: directionsQuery.isLoading,
        route,
        mappablePlaces,
      }),
    [
      mode,
      directions,
      directionsQuery.error,
      directionsQuery.isLoading,
      route,
      mappablePlaces,
    ],
  )
  const footLinks = useMemo(
    () => getFootLinks(directions, mappablePlaces),
    [directions, mappablePlaces],
  )
  const legsByPlace = useMemo(
    () =>
      new Map((directions?.legs ?? []).map((leg) => [leg.fromPlaceId, leg])),
    [directions],
  )
  const stopsByPlace = useMemo(
    () =>
      new Map((directions?.stops ?? []).map((stop) => [stop.placeId, stop])),
    [directions],
  )
  const line = view.line
  const distance = formatDistance(view.distanceMeters)
  const duration = formatDuration(view.durationMinutes)

  const changeMode = (next) => {
    setModeState((state) => ({ ...state, mode: next }))
    setSearchParams(
      (params) => {
        const updated = new URLSearchParams(params)
        if (next === 'walking') updated.delete('mode')
        else updated.set('mode', next)
        return updated
      },
      { replace: true },
    )
  }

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

                <TravelModeSwitch value={mode} onChange={changeMode} />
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
                            footLinks={footLinks}
                            selectedId={selectedId}
                            onSelect={handleMapSelect}
                          />
                        </Suspense>

                        <RouteModeNote
                          mode={mode}
                          view={view}
                          directions={directions}
                          route={route}
                          footLinks={footLinks}
                          onRetry={directionsQuery.reload}
                        />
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
                        leg={legsByPlace.get(place.id)}
                        stop={stopsByPlace.get(place.id)}
                        mode={mode}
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
