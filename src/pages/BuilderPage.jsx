import { lazy, Suspense, useEffect, useMemo, useRef, useState } from 'react'
import { useNavigate, useSearchParams } from 'react-router-dom'
import '../App.css'

import ErrorState from '../components/ErrorState'
import Footer from '../components/Footer'
import Header from '../components/Header'
import LoadingState from '../components/LoadingState'
import SavedRoutes from '../components/SavedRoutes'
import TravelModeSwitch from '../components/TravelModeSwitch'
import { useApiQuery } from '../hooks/useApiQuery'
import { useDebouncedValue } from '../hooks/useDebouncedValue'
import { useFormatters } from '../hooks/useFormatters'
import {
  getPlace,
  getPlaces,
  getPlacesDirections,
} from '../services/routeService'
import {
  MAX_CUSTOM_ROUTES,
  MAX_STOPS,
  MIN_STOPS,
  useCustomRoutesStore,
} from '../store/customRoutesStore'
import { useRoutePreferencesStore } from '../store/routePreferencesStore'
import { buildBuilderPath, parsePlaceIds } from '../utils/builder'
import {
  getFootLinks,
  hasCoordinates,
  sanitizePathCoordinates,
} from '../utils/routeMap'
import { normalizeTravelMode } from '../utils/travelModes'

// Leaflet and its CSS are loaded only when the first stop is added.
const RouteMap = lazy(() => import('../components/RouteMap'))

const DEBOUNCE_MS = 400
const MAX_LISTED_PLACES = 100
const NO_PLACES = []
const NO_LINE = { kind: 'none', positions: [] }

/** Moves one item of an array by `delta` positions (a new array). */
function move(list, index, delta) {
  const target = index + delta
  if (target < 0 || target >= list.length) return list
  const copy = [...list]
  ;[copy[index], copy[target]] = [copy[target], copy[index]]
  return copy
}

function errorStatus(error) {
  if (error.status === 404) return 'no-route'
  if (error.status === 422) return 'different-cities'
  if (error.status === 400) return 'bad-request'
  return 'unavailable'
}

function BuilderPage() {
  const {
    t,
    distance: formatDistance,
    duration: formatDuration,
  } = useFormatters()
  const [searchParams] = useSearchParams()
  const navigate = useNavigate()

  const cityId = useRoutePreferencesStore((state) => state.cityId)
  const cities = useRoutePreferencesStore((state) => state.cities)
  const setCityId = useRoutePreferencesStore((state) => state.setCityId)
  const addRoute = useCustomRoutesStore((state) => state.add)

  const [ids, setIds] = useState([])
  const [mode, setMode] = useState(() =>
    normalizeTravelMode(searchParams.get('mode')),
  )
  // Ids from the link or a saved route still to be checked against the city.
  const [pending, setPending] = useState(() => {
    const initial = parsePlaceIds(searchParams.get('places'))
    return initial.length > 0
      ? { ids: initial, mode: null, opened: null }
      : null
  })
  const [ownerCityId, setOwnerCityId] = useState(null)
  const [dropped, setDropped] = useState(0)
  const [query, setQuery] = useState('')
  const [announcement, setAnnouncement] = useState('')
  const [feedback, setFeedback] = useState('')
  const [selectedId, setSelectedId] = useState(null)
  const [name, setName] = useState('')
  const [nameError, setNameError] = useState('')
  const [showLink, setShowLink] = useState(false)
  const foreignChecked = useRef(false)
  const pendingFocus = useRef(null)
  const searchRef = useRef(null)

  // Stops belong to one city: another city in the header starts a new route.
  if (cityId != null && ownerCityId !== cityId && !pending) {
    setOwnerCityId(cityId)
    if (ownerCityId != null) {
      setIds([])
      setDropped(0)
    }
  }

  const placesQuery = useApiQuery(`places:${cityId}`, (signal) =>
    cityId == null ? Promise.resolve(NO_PLACES) : getPlaces(cityId, { signal }),
  )
  const places = placesQuery.data ?? NO_PLACES
  const placesReady =
    cityId != null && !placesQuery.isLoading && placesQuery.data != null
  const placesById = useMemo(
    () => new Map(places.map((place) => [place.id, place])),
    [places],
  )

  // Validates ids from the URL / a saved route against the city's places.
  // Places of another city switch the header city (asked from the API once).
  useEffect(() => {
    if (!pending || !placesReady) return undefined

    const finish = () => {
      const kept = pending.ids.filter((id) =>
        hasCoordinates(placesById.get(id)),
      )
      setIds(kept)
      if (pending.mode) setMode(pending.mode)
      setDropped(pending.ids.length - kept.length)
      setOwnerCityId(cityId)
      setPending(null)
      if (pending.opened) {
        setFeedback(t('builder.opened', { name: pending.opened }))
      }
    }

    const first = pending.ids[0]
    if (foreignChecked.current || placesById.has(first)) {
      finish()
      return undefined
    }

    foreignChecked.current = true
    const controller = new AbortController()
    getPlace(first, { signal: controller.signal }).then(
      (place) => {
        if (controller.signal.aborted) return
        if (place.cityId !== cityId) setCityId(place.cityId)
        else finish()
      },
      () => {
        if (!controller.signal.aborted) finish()
      },
    )
    return () => controller.abort()
  }, [pending, placesReady, placesById, cityId, setCityId, t])

  // The URL mirrors the route (shareable); replace keeps the history clean.
  useEffect(() => {
    if (pending) return
    const wanted = ids.length > 0 ? { places: ids.join(','), mode } : null
    const current = {
      places: searchParams.get('places'),
      mode: searchParams.get('mode'),
    }
    const same = wanted
      ? current.places === wanted.places && current.mode === wanted.mode
      : current.places === null && current.mode === null
    if (!same) {
      navigate(
        {
          search: wanted ? `?places=${wanted.places}&mode=${wanted.mode}` : '',
        },
        { replace: true },
      )
    }
  }, [pending, ids, mode, searchParams, navigate])

  // Keyboard focus follows the item that was moved or removed.
  useEffect(() => {
    const selector = pendingFocus.current
    pendingFocus.current = null
    if (!selector) return
    const candidates = document.querySelectorAll(selector)
    const target =
      [...candidates].find((el) => !el.disabled) ?? searchRef.current
    target?.focus()
  }, [ids])

  const stops = useMemo(
    () =>
      ids
        .filter((id) => placesById.has(id))
        .map((id, index) => ({ ...placesById.get(id), number: index + 1 })),
    [ids, placesById],
  )
  const stopIds = stops.map((stop) => stop.id)

  const requestKey =
    stops.length >= MIN_STOPS ? `${stopIds.join(',')}|${mode}` : null
  const debouncedKey = useDebouncedValue(requestKey, DEBOUNCE_MS)
  const directionsQuery = useApiQuery(
    `builder-directions:${debouncedKey}`,
    (signal) => {
      if (!debouncedKey) return Promise.resolve(null)
      const [idPart, modePart] = debouncedKey.split('|')
      return getPlacesDirections(idPart.split(',').map(Number), modePart, {
        signal,
      })
    },
  )
  const directions = directionsQuery.data

  let status = 'idle'
  if (requestKey) {
    if (debouncedKey !== requestKey || directionsQuery.isLoading) {
      status = 'loading'
    } else if (directionsQuery.error) {
      status = errorStatus(directionsQuery.error)
    } else if (
      directions &&
      sanitizePathCoordinates(directions.coordinates).length >= 2
    ) {
      status = 'computed'
    } else {
      status = 'unavailable'
    }
  }
  const computed = status === 'computed'

  // Only a computed route is drawn: never a straight line between the stops.
  const line = computed
    ? {
        kind: 'path',
        positions: sanitizePathCoordinates(directions.coordinates),
      }
    : NO_LINE
  const footLinks = useMemo(
    () => (computed ? getFootLinks(directions, stops) : []),
    [computed, directions, stops],
  )
  const legsByPlace = new Map(
    (computed ? directions.legs : []).map((leg) => [leg.fromPlaceId, leg]),
  )

  const cityNames = useMemo(
    () =>
      new Map(cities.map((city) => [city.id, city.displayName ?? city.name])),
    [cities],
  )
  const cityName = cityNames.get(cityId)
  const modeName = t(`route.modeName.${mode}`)

  const normalizedQuery = query.trim().toLowerCase()
  const matches = places.filter(
    (place) =>
      !normalizedQuery || place.name.toLowerCase().includes(normalizedQuery),
  )
  const isFull = ids.length >= MAX_STOPS

  const addPlace = (place) => {
    if (ids.includes(place.id)) return
    if (isFull) {
      setAnnouncement(t('builder.limitReached', { max: MAX_STOPS }))
      return
    }
    setIds([...ids, place.id])
    setAnnouncement(
      t('builder.announceAdded', {
        name: place.name,
        position: ids.length + 1,
        total: ids.length + 1,
      }),
    )
  }

  const movePlace = (index, delta) => {
    const place = stops[index]
    const next = move(stopIds, index, delta)
    if (next === stopIds) return
    const direction = delta < 0 ? 'up' : 'down'
    pendingFocus.current = `[data-stop="${place.id}"] [data-action="${direction}"], [data-stop="${place.id}"] [data-action="${direction === 'up' ? 'down' : 'up'}"]`
    setIds(next)
    setAnnouncement(
      t('builder.announceMoved', {
        name: place.name,
        position: index + delta + 1,
        total: stopIds.length,
      }),
    )
  }

  const removePlace = (index) => {
    const place = stops[index]
    const next = stopIds.filter((id) => id !== place.id)
    const successor = next[index] ?? next[index - 1]
    pendingFocus.current = successor
      ? `[data-stop="${successor}"] [data-action="remove"]`
      : '#builder-search'
    setIds(next)
    setAnnouncement(t('builder.announceRemoved', { name: place.name }))
  }

  const changeMode = (next) => {
    setMode(next)
  }

  const save = (event) => {
    event.preventDefault()
    setFeedback('')

    if (stops.length < MIN_STOPS) {
      setNameError(t('builder.saveNeedsStops', { min: MIN_STOPS }))
      return
    }
    const result = addRoute({ name, cityId, placeIds: stopIds, mode })
    if (result.ok) {
      setName('')
      setNameError('')
      setFeedback(t('builder.saved', { name: result.route.name }))
    } else if (result.error === 'limit') {
      setNameError(t('builder.saveLimit', { max: MAX_CUSTOM_ROUTES }))
    } else {
      setNameError(t('builder.nameInvalid'))
    }
  }

  const openSaved = (route) => {
    foreignChecked.current = false
    setIds([])
    setMode(route.mode)
    setDropped(0)
    setFeedback('')
    setPending({ ids: route.placeIds, mode: route.mode, opened: route.name })
    if (route.cityId !== cityId) setCityId(route.cityId)
  }

  const shareUrl = `${window.location.origin}${buildBuilderPath(stopIds, mode)}`

  const copyLink = async () => {
    try {
      await navigator.clipboard.writeText(shareUrl)
      setShowLink(false)
      setFeedback(t('builder.copied'))
    } catch {
      // No clipboard access (insecure context, permissions): show the link.
      setShowLink(true)
      setFeedback('')
    }
  }

  const showPlacesError = !placesQuery.isLoading && placesQuery.error

  return (
    <div className="app">
      <Header />

      <main className="container" id="main" tabIndex={-1}>
        <section className="route-section builder">
          <span className="route-label">{t('builder.label')}</span>
          <h1>{t('builder.title')}</h1>
          <p className="builder-intro">
            {cityName
              ? t('builder.intro', { city: cityName, max: MAX_STOPS })
              : t('builder.introNoCity', { max: MAX_STOPS })}
          </p>

          <div className="visually-hidden" role="status" aria-live="polite">
            {announcement}
          </div>

          {dropped > 0 && (
            <p className="builder-notice" role="status">
              {t('builder.dropped', { count: dropped })}
            </p>
          )}

          <div className="builder-layout">
            <div className="builder-column">
              <TravelModeSwitch value={mode} onChange={changeMode} />

              <section aria-labelledby="builder-stops-title">
                <h2 id="builder-stops-title">
                  {t('builder.stopsHeading')}{' '}
                  <span className="builder-count">
                    {t('builder.stopsCount', { count: stops.length })}
                  </span>
                </h2>

                {pending ? (
                  <LoadingState>{t('builder.resolving')}</LoadingState>
                ) : stops.length === 0 ? (
                  <p className="builder-hint">
                    {t('builder.stopsHint', { min: MIN_STOPS, max: MAX_STOPS })}
                  </p>
                ) : (
                  <>
                    {stops.length < MIN_STOPS && (
                      <p className="builder-hint">
                        {t('builder.stopsHint', {
                          min: MIN_STOPS,
                          max: MAX_STOPS,
                        })}
                      </p>
                    )}
                    <ol
                      className="builder-stops"
                      aria-label={t('builder.stopsLabel')}
                    >
                      {stops.map((stop, index) => {
                        const leg = legsByPlace.get(stop.id)
                        return (
                          <li
                            key={stop.id}
                            data-stop={stop.id}
                            className={`builder-stop${stop.id === selectedId ? ' is-selected' : ''}`}
                          >
                            <span
                              className="route-stop-number"
                              aria-hidden="true"
                            >
                              {String(stop.number).padStart(2, '0')}
                            </span>
                            <div className="builder-stop-body">
                              <strong>{stop.name}</strong>
                              {leg && (
                                <span className="builder-leg">
                                  {t('builder.leg', {
                                    distance:
                                      formatDistance(leg.distanceMeters) ??
                                      t('units.meters', { value: 0 }),
                                    duration:
                                      formatDuration(
                                        leg.durationSeconds / 60,
                                      ) ?? t('units.minutes', { value: 0 }),
                                  })}
                                </span>
                              )}
                            </div>
                            <div className="builder-actions">
                              <button
                                type="button"
                                className="builder-button builder-button-quiet"
                                data-action="up"
                                disabled={index === 0}
                                aria-label={t('builder.moveUpAria', {
                                  name: stop.name,
                                })}
                                onClick={() => movePlace(index, -1)}
                              >
                                {t('builder.moveUp')}
                              </button>
                              <button
                                type="button"
                                className="builder-button builder-button-quiet"
                                data-action="down"
                                disabled={index === stops.length - 1}
                                aria-label={t('builder.moveDownAria', {
                                  name: stop.name,
                                })}
                                onClick={() => movePlace(index, 1)}
                              >
                                {t('builder.moveDown')}
                              </button>
                              <button
                                type="button"
                                className="builder-button builder-button-quiet"
                                data-action="remove"
                                aria-label={t('builder.removeAria', {
                                  name: stop.name,
                                })}
                                onClick={() => removePlace(index)}
                              >
                                {t('builder.remove')}
                              </button>
                            </div>
                          </li>
                        )
                      })}
                    </ol>
                  </>
                )}
                {isFull && (
                  <p className="builder-hint" role="status">
                    {t('builder.limitReached', { max: MAX_STOPS })}
                  </p>
                )}
              </section>

              <section aria-labelledby="builder-places-title">
                <h2 id="builder-places-title">{t('builder.placesHeading')}</h2>

                <label htmlFor="builder-search" className="builder-label">
                  {t('builder.searchLabel')}
                </label>
                <input
                  id="builder-search"
                  ref={searchRef}
                  type="search"
                  className="builder-input"
                  value={query}
                  placeholder={t('builder.searchPlaceholder')}
                  onChange={(event) => setQuery(event.target.value)}
                />

                {placesQuery.isLoading && (
                  <LoadingState>{t('builder.loadingPlaces')}</LoadingState>
                )}

                {showPlacesError && (
                  <ErrorState
                    error={placesQuery.error}
                    onRetry={placesQuery.reload}
                  />
                )}

                {placesReady && places.length === 0 && (
                  <p className="builder-hint">{t('builder.noPlaces')}</p>
                )}

                {placesReady && places.length > 0 && matches.length === 0 && (
                  <p className="builder-hint">{t('builder.noMatches')}</p>
                )}

                {placesReady && matches.length > 0 && (
                  <ul
                    className="builder-places"
                    aria-label={t('builder.placesLabel')}
                  >
                    {matches.slice(0, MAX_LISTED_PLACES).map((place) => {
                      const added = ids.includes(place.id)
                      const usable = hasCoordinates(place)
                      return (
                        <li key={place.id} className="builder-place">
                          <div className="builder-place-info">
                            <strong>{place.name}</strong>
                            {place.address && <span>{place.address}</span>}
                            {!usable && (
                              <span>{t('common.noCoordinates')}</span>
                            )}
                          </div>
                          <button
                            type="button"
                            className="builder-button"
                            disabled={!usable}
                            aria-disabled={added || isFull ? 'true' : undefined}
                            aria-label={t('builder.addAria', {
                              name: place.name,
                            })}
                            onClick={() => addPlace(place)}
                          >
                            {added ? t('builder.added') : t('builder.add')}
                          </button>
                        </li>
                      )
                    })}
                  </ul>
                )}
                {matches.length > MAX_LISTED_PLACES && (
                  <p className="builder-hint">
                    {t('builder.moreResults', { count: MAX_LISTED_PLACES })}
                  </p>
                )}
              </section>
            </div>

            <div className="builder-column builder-map-column">
              {stops.length > 0 ? (
                <Suspense
                  fallback={
                    <LoadingState>{t('route.loadingMap')}</LoadingState>
                  }
                >
                  <RouteMap
                    places={stops}
                    line={line}
                    footLinks={footLinks}
                    userPosition={null}
                    selectedId={selectedId}
                    onSelect={setSelectedId}
                  />
                </Suspense>
              ) : (
                <div className="empty-state">{t('builder.emptyMap')}</div>
              )}

              {status === 'idle' && stops.length > 0 && (
                <p className="route-map-note" role="status">
                  {t('builder.needMore', { min: MIN_STOPS })}
                </p>
              )}

              {status === 'loading' && (
                <p className="route-map-note" role="status">
                  {t('route.calculating')}
                </p>
              )}

              {computed && (
                <div className="builder-summary" role="status">
                  <strong>
                    {t('builder.total', {
                      distance:
                        formatDistance(directions.distanceMeters) ??
                        t('units.meters', { value: 0 }),
                      duration:
                        formatDuration(directions.durationSeconds / 60) ??
                        t('units.minutes', { value: 0 }),
                    })}
                  </strong>
                  <p className="route-map-note">
                    {modeName}.{' '}
                    {mode === 'driving' && `${t('route.drivingNote')} `}
                    {footLinks.length > 0 && `${t('route.footNote')} `}
                    {directions.attribution}
                  </p>
                </div>
              )}

              {[
                'no-route',
                'different-cities',
                'bad-request',
                'unavailable',
              ].includes(status) && (
                <p
                  className="route-map-note route-map-note-warning"
                  role="status"
                >
                  {status === 'no-route' &&
                    t('route.noRoute', { mode: modeName })}
                  {status === 'different-cities' &&
                    t('builder.differentCities')}
                  {status === 'bad-request' && t('builder.badRequest')}
                  {status === 'unavailable' &&
                    t('route.routingUnavailable')}{' '}
                  {status === 'unavailable' && (
                    <button
                      type="button"
                      className="link-button"
                      onClick={directionsQuery.reload}
                    >
                      {t('common.retry')}
                    </button>
                  )}
                </p>
              )}

              <form className="builder-save" onSubmit={save} noValidate>
                <label htmlFor="builder-name" className="builder-label">
                  {t('builder.nameLabel')}
                </label>
                <div className="builder-field-row">
                  <input
                    id="builder-name"
                    type="text"
                    className="builder-input"
                    value={name}
                    placeholder={t('builder.namePlaceholder')}
                    aria-invalid={nameError ? 'true' : undefined}
                    aria-describedby={
                      nameError ? 'builder-name-error' : undefined
                    }
                    onChange={(event) => {
                      setName(event.target.value)
                      setNameError('')
                    }}
                  />
                  <button type="submit" className="builder-button">
                    {t('builder.save')}
                  </button>
                </div>
                {nameError && (
                  <p
                    id="builder-name-error"
                    className="builder-error"
                    role="alert"
                  >
                    {nameError}
                  </p>
                )}
                <p className="route-map-note">{t('builder.storageNote')}</p>
              </form>

              <div className="builder-share">
                <button
                  type="button"
                  className="builder-button builder-button-quiet"
                  disabled={stops.length === 0}
                  onClick={copyLink}
                >
                  {t('builder.copyLink')}
                </button>
                {showLink && stops.length > 0 && (
                  <div className="builder-link-fallback">
                    <label htmlFor="builder-link" className="builder-label">
                      {t('builder.copyFallback')}
                    </label>
                    <input
                      id="builder-link"
                      type="text"
                      className="builder-input"
                      readOnly
                      value={shareUrl}
                      onFocus={(event) => event.target.select()}
                    />
                  </div>
                )}
              </div>

              {feedback && (
                <p className="builder-feedback" role="status">
                  {feedback}
                </p>
              )}
            </div>
          </div>

          <SavedRoutes
            cityNames={cityNames}
            onOpen={openSaved}
            onMessage={setFeedback}
          />
        </section>
      </main>

      <Footer />
    </div>
  )
}

export default BuilderPage
