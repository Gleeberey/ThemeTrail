import { lazy, Suspense, useMemo, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Link, useParams, useSearchParams } from 'react-router-dom'
import '../App.css'
import DescriptionText from '../components/DescriptionText'
import GpxButton from '../components/GpxButton'
import Header from '../components/Header'
import Footer from '../components/Footer'
import ShareControl from '../components/ShareControl'
import RoutePlaceItem from '../components/RoutePlaceItem'
import FavoriteButton from '../components/FavoriteButton'
import GeolocationMessage from '../components/GeolocationMessage'
import ErrorState from '../components/ErrorState'
import LoadingState from '../components/LoadingState'
import TravelModeSwitch from '../components/TravelModeSwitch'
import { useFormatters } from '../hooks/useFormatters'
import { useGeolocation } from '../hooks/useGeolocation'
import { useApiQuery } from '../hooks/useApiQuery'
import { getDirections, getRoute } from '../services/routeService'
import {
  chooseModeView,
  getFootLinks,
  getMappablePlaces,
  orderPlaces,
} from '../utils/routeMap'
import { NEAR_ROUTE_METERS, nearestPlace } from '../utils/geo'
import { buildBuilderPath } from '../utils/builder'
import { OSRM_ATTRIBUTION } from '../utils/gpx'
import { normalizeTravelMode } from '../utils/travelModes'

import WeatherWidget from '../components/WeatherWidget'
import { getLocalizedCityForms, pluralizePlaces } from '../utils/cityNames'

// Leaflet and its CSS are loaded only when a route with coordinates is opened.
const RouteMap = lazy(() => import('../components/RouteMap'))

function prefersReducedMotion() {
  return window.matchMedia?.('(prefers-reduced-motion: reduce)').matches
}

/** Status line under the map: what is drawn, its source and its limits. */
function RouteModeNote({ mode, view, directions, route, footLinks, onRetry }) {
  const { t } = useTranslation()
  const modeName = t(`route.modeName.${mode}`)

  if (view.status === 'computed') {
    return (
      <p className="route-map-note" role="status">
        {modeName}. {mode === 'driving' && `${t('route.drivingNote')} `}
        {footLinks.length > 0 && `${t('route.footNote')} `}
        {directions.attribution}
      </p>
    )
  }

  if (view.status === 'loading') {
    return (
      <p className="route-map-note" role="status">
        {t('route.calculating')}
      </p>
    )
  }

  if (mode === 'walking') {
    // The stored walking path of the catalog is shown instead.
    return route?.path ? (
      <p className="route-map-note" role="status">
        {t('route.modeName.walking')}. {route.path.attribution}
      </p>
    ) : null
  }

  return (
    <p className="route-map-note route-map-note-warning" role="status">
      {view.status === 'no-route'
        ? t('route.noRoute', { mode: modeName })
        : t('route.routingUnavailable')}{' '}
      {view.status === 'unavailable' && (
        <button type="button" className="link-button" onClick={onRetry}>
          {t('common.retry')}
        </button>
      )}
    </p>
  )
}

function RoutePage() {
  const {
    t,
    language,
    distance: formatDistance,
    duration: formatDuration,
  } = useFormatters()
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
  const geo = useGeolocation()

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
  const nearest = useMemo(
    () => nearestPlace(geo.position, mappablePlaces),
    [geo.position, mappablePlaces],
  )
  const line = view.line
  const distance = formatDistance(view.distanceMeters)
  const duration = formatDuration(view.durationMinutes)

  // The GPX track is the line drawn on the map: computed directions or the
  // stored walking path. An approximate straight line is never exported.
  const gpxTrack = line.kind === 'path' ? line.positions : []
  const gpxAttribution =
    view.status === 'computed'
      ? directions.attribution || OSRM_ATTRIBUTION
      : route?.path?.attribution
  const gpxDescription = [
    t(`route.modeName.${mode}`),
    gpxTrack.length > 0 ? gpxAttribution : null,
  ]
    .filter(Boolean)
    .join('. ')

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
          {isLoading && <LoadingState>{t('route.loading')}</LoadingState>}

          {!isLoading && error && (
            <ErrorState
              error={error}
              notFoundMessage={t('route.notFound')}
              onRetry={reload}
              backTo={{ to: '/routes', label: t('route.backToRoutes') }}
            />
          )}

          {!isLoading && !error && route && (
            <>
              <div className="route-header">
                <div>
                  <span className="route-label">{t('route.label')}</span>

                  <div className="route-title-row">
                    <h1>{route.title}</h1>

                    <FavoriteButton routeId={route.id} title={route.title} />
                  </div>

                  <DescriptionText item={route} text={route.description} />

                  <div className="route-meta">
                    <span>{route.cityName}</span>
                    <span>{pluralizePlaces(t, places.length)}</span>
                    {distance && <span>{distance}</span>}
                    {duration && <span>{duration}</span>}
                  </div>

                  <div className="route-actions">
                    <ShareControl
                      url={window.location.href}
                      title={route.title}
                    />
                    <GpxButton
                      name={route.title}
                      mode={mode}
                      description={gpxDescription}
                      places={mappablePlaces}
                      track={gpxTrack}
                    />
                  </div>
                </div>

                <TravelModeSwitch value={mode} onChange={changeMode} />
              </div>

              {places.length > 0 ? (
                <div className="route-layout">
                  <div className="route-map-column">
                    {mappablePlaces.length > 0 ? (
                      <>
                        <div className="locate-controls">
                          {geo.status === 'located' ? (
                            <button
                              type="button"
                              className="locate-button"
                              onClick={geo.clear}
                            >
                              {t('geo.hideMyLocation')}
                            </button>
                          ) : (
                            <button
                              type="button"
                              className="locate-button"
                              onClick={geo.locate}
                              disabled={geo.status === 'locating'}
                            >
                              {t('geo.showMyLocation')}
                            </button>
                          )}
                          <span className="route-map-note locate-privacy">
                            {t('geo.privacy')}
                          </span>
                        </div>
                        <GeolocationMessage status={geo.status} />

                        <Suspense
                          fallback={
                            <LoadingState>{t('route.loadingMap')}</LoadingState>
                          }
                        >
                          <RouteMap
                            places={mappablePlaces}
                            line={line}
                            footLinks={footLinks}
                            userPosition={geo.position}
                            selectedId={selectedId}
                            onSelect={handleMapSelect}
                          />
                        </Suspense>

                        {nearest && (
                          <p
                            className="route-map-note locate-result"
                            role="status"
                          >
                            {t('geo.nearestStopBefore')}{' '}
                            <button
                              type="button"
                              className="link-button"
                              onClick={() => setSelectedId(nearest.place.id)}
                            >
                              {nearest.place.name}
                            </button>
                            {t('geo.nearestStopAfter', {
                              distance: formatDistance(
                                Math.max(nearest.distance, 1),
                              ),
                            })}
                          </p>
                        )}

                        {nearest && nearest.distance > NEAR_ROUTE_METERS && (
                          <p className="route-map-note" role="status">
                            {t('geo.farFromRoute', {
                              distance: formatDistance(nearest.distance),
                            })}
                          </p>
                        )}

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
                            {t('route.approximate')}
                          </p>
                        )}
                      </>
                    ) : (
                      <div className="empty-state">
                        {t('route.noCoordinates')}
                      </div>
                    )}

                    <WeatherWidget
                      cityId={route.cityId}
                      cityName={
                        getLocalizedCityForms(
                          { name: route.cityName },
                          language,
                        )?.nominative ?? route.cityName
                      }
                      hours={4}
                      compact
                    />
                  </div>

                  {/* Keeps the heading order h1 > h2 > h3 for the stops. */}
                  <h2 id="route-stops-title" className="visually-hidden">
                    {t('route.stopsLabel')}
                  </h2>
                  <ol
                    className="route-stops"
                    aria-labelledby="route-stops-title"
                  >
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
                <div className="empty-state">{t('route.noPlaces')}</div>
              )}

              <div
                style={{
                  marginTop: '32px',
                  display: 'flex',
                  flexWrap: 'wrap',
                  gap: '12px',
                }}
              >
                <Link to="/routes" className="hero-button">
                  {t('route.allRoutes')}
                </Link>
                {mappablePlaces.length >= 2 && (
                  <Link
                    to={buildBuilderPath(
                      mappablePlaces.map((place) => place.id).slice(0, 12),
                      mode,
                    )}
                    className="hero-button"
                  >
                    {t('route.startFromThis')}
                  </Link>
                )}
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
