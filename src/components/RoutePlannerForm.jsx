import { lazy, Suspense, useEffect, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'

import ErrorState from './ErrorState'
import GeolocationMessage from './GeolocationMessage'
import LoadingState from './LoadingState'
import PlannedWalk from './PlannedWalk'
import { useApiQuery } from '../hooks/useApiQuery'
import { useFormatters } from '../hooks/useFormatters'
import { useGeolocation } from '../hooks/useGeolocation'
import { isAbortError } from '../services/apiClient'
import { getPlaces, getThemes, planRoute } from '../services/routeService'
import { useRoutePreferencesStore } from '../store/routePreferencesStore'
import { hasCoordinates } from '../utils/routeMap'

// Leaflet loads only when the user chooses to pick the start on the map.
const StartPointMap = lazy(() => import('./StartPointMap'))

const DURATIONS = [60, 90, 120, 150, 180]
const START_KINDS = ['place', 'location', 'map']
const NO_PLACES = []
// Problem Details reasons of POST /api/routes/plan that have their own message.
const PLAN_REASONS = ['start-too-far', 'budget-too-short', 'no-places']

/** Message of a planning error with a known reason, or null. */
function reasonMessage(error, t, formatDistance) {
  if (!PLAN_REASONS.includes(error?.reason)) return null
  if (error.reason === 'start-too-far') {
    return t('planner.errors.startTooFar', {
      distance:
        formatDistance(error.problem?.distanceMeters) ??
        t('units.kilometers', { value: 10 }),
    })
  }
  if (error.reason === 'budget-too-short') {
    const needed = error.problem?.neededMinutes
    return needed
      ? t('planner.errors.budgetTooShortNeeded', { minutes: needed })
      : t('planner.errors.budgetTooShort')
  }
  return t('planner.errors.noPlaces')
}

function RoutePlannerForm() {
  const { t } = useTranslation()
  const { distance: formatDistance } = useFormatters()
  const duration = useRoutePreferencesStore((state) => state.duration)
  const startPoint = useRoutePreferencesStore((state) => state.startPoint)
  const cityId = useRoutePreferencesStore((state) => state.cityId)
  const cities = useRoutePreferencesStore((state) => state.cities)
  const citiesStatus = useRoutePreferencesStore((state) => state.citiesStatus)
  const selectedThemeSlug = useRoutePreferencesStore(
    (state) => state.selectedThemeSlug,
  )
  const setSelectedThemeSlug = useRoutePreferencesStore(
    (state) => state.setSelectedThemeSlug,
  )
  const setDuration = useRoutePreferencesStore((state) => state.setDuration)
  const setStartPoint = useRoutePreferencesStore((state) => state.setStartPoint)
  const loadCities = useRoutePreferencesStore((state) => state.loadCities)

  const [startKind, setStartKind] = useState(
    () => useRoutePreferencesStore.getState().startPoint?.kind ?? 'place',
  )
  const [errors, setErrors] = useState({})
  // idle | loading | success | error
  const [status, setStatus] = useState('idle')
  const [plan, setPlan] = useState(null)
  const [plannedStart, setPlannedStart] = useState(null)
  const [requestError, setRequestError] = useState(null)
  const controllerRef = useRef(null)
  const geo = useGeolocation()

  const themesQuery = useApiQuery('planner-themes', (signal) =>
    getThemes({ signal }),
  )
  const themes = themesQuery.data ?? []
  const theme = themes.find((item) => item.slug === selectedThemeSlug)

  const placesQuery = useApiQuery(`planner-places:${cityId}`, (signal) =>
    cityId == null ? Promise.resolve(NO_PLACES) : getPlaces(cityId, { signal }),
  )
  const places = (placesQuery.data ?? NO_PLACES).filter(hasCoordinates)
  const city = cities.find((item) => item.id === cityId)
  const cityCenter =
    city?.latitude != null && city?.longitude != null
      ? [city.latitude, city.longitude]
      : places[0]
        ? [places[0].latitude, places[0].longitude]
        : null

  const isPreparing =
    themesQuery.isLoading ||
    (cityId === null && citiesStatus !== 'error' && citiesStatus !== 'loaded')

  useEffect(() => {
    loadCities()
  }, [loadCities])

  // Abort a pending request when the form unmounts.
  useEffect(() => () => controllerRef.current?.abort(), [])

  function resetResult() {
    controllerRef.current?.abort()
    setStatus('idle')
    setPlan(null)
  }

  // A start belongs to one city: another city in the header clears it.
  const startCityRef = useRef(cityId)
  useEffect(() => {
    if (startCityRef.current === cityId) return
    startCityRef.current = cityId
    controllerRef.current?.abort()
    setStartPoint(null)
    setStatus('idle')
    setPlan(null)
  }, [cityId, setStartPoint])

  // A new location fix becomes the start while "my location" is chosen.
  useEffect(() => {
    if (startKind === 'location' && geo.position) {
      setStartPoint({
        kind: 'location',
        latitude: geo.position.lat,
        longitude: geo.position.lon,
        accuracy: geo.position.accuracy,
      })
    }
  }, [geo.position, startKind, setStartPoint])

  function chooseKind(kind) {
    setStartKind(kind)
    setStartPoint(null)
    setErrors({})
    resetResult()
    if (kind !== 'location') geo.clear()
  }

  function choosePlace(placeId) {
    const place = places.find((item) => item.id === Number(placeId))
    setStartPoint(
      place
        ? {
            kind: 'place',
            placeId: place.id,
            latitude: place.latitude,
            longitude: place.longitude,
          }
        : null,
    )
    resetResult()
  }

  async function requestPlan() {
    controllerRef.current?.abort()

    if (cityId === null || !theme) {
      // Cities or themes failed to load, so there is nothing to plan.
      setRequestError({ status: 0 })
      setStatus('error')
      return
    }

    const controller = new AbortController()
    controllerRef.current = controller
    const start = {
      latitude: startPoint.latitude,
      longitude: startPoint.longitude,
    }

    setStatus('loading')
    setRequestError(null)

    try {
      const result = await planRoute(
        { cityId, themeId: theme.id, durationMinutes: duration, start },
        { signal: controller.signal },
      )
      setPlan(result)
      setPlannedStart(start)
      setStatus('success')
    } catch (error) {
      if (isAbortError(error) || controller.signal.aborted) return
      setRequestError(error)
      setStatus('error')
    }
  }

  function handleSubmit(event) {
    event.preventDefault()

    const newErrors = {}
    if (!startPoint) {
      newErrors.startPoint = t(`planner.startRequired.${startKind}`)
    }
    if (duration < 60 || duration > 180) {
      newErrors.duration = t('planner.durationRange')
    }
    setErrors(newErrors)

    if (Object.keys(newErrors).length === 0) requestPlan()
  }

  const reason =
    status === 'error' && reasonMessage(requestError, t, formatDistance)

  return (
    <section className="planner-section">
      <div className="section-heading">
        <div>
          <h2>{t('planner.title')}</h2>
          <p>{t('planner.subtitle')}</p>
        </div>

        <span className="section-number">{t('planner.number')}</span>
      </div>

      <form className="planner-form" onSubmit={handleSubmit} noValidate>
        <fieldset className="planner-field planner-start">
          <legend>{t('planner.startPoint')}</legend>

          <div className="planner-start-kinds">
            {START_KINDS.map((kind) => (
              <label key={kind} className="planner-checkbox">
                <input
                  type="radio"
                  name="startKind"
                  value={kind}
                  checked={startKind === kind}
                  onChange={() => chooseKind(kind)}
                />
                {t(`planner.startKinds.${kind}`)}
              </label>
            ))}
          </div>

          {startKind === 'place' && (
            <>
              <label htmlFor="startPlace">{t('planner.startPlace')}</label>
              <select
                id="startPlace"
                value={startPoint?.placeId ?? ''}
                aria-invalid={errors.startPoint ? 'true' : undefined}
                onChange={(event) => choosePlace(event.target.value)}
              >
                <option value="">{t('planner.startPlacePlaceholder')}</option>
                {places.map((place) => (
                  <option key={place.id} value={place.id}>
                    {place.name}
                  </option>
                ))}
              </select>
            </>
          )}

          {startKind === 'location' && (
            <div className="planner-start-location">
              <button
                type="button"
                className="locate-button"
                onClick={geo.locate}
                disabled={geo.status === 'locating'}
              >
                {t('planner.useMyLocation')}
              </button>
              <GeolocationMessage status={geo.status} />
              {startPoint?.kind === 'location' && (
                <span className="route-map-note" role="status">
                  {t('planner.locationSet', {
                    accuracy: Math.round(startPoint.accuracy ?? 0),
                  })}
                </span>
              )}
            </div>
          )}

          {startKind === 'map' && cityCenter && (
            <>
              <span className="route-map-note">{t('planner.mapHint')}</span>
              <Suspense
                fallback={<LoadingState>{t('route.loadingMap')}</LoadingState>}
              >
                <StartPointMap
                  key={cityId}
                  center={cityCenter}
                  value={startPoint?.kind === 'map' ? startPoint : null}
                  onPick={(point) => {
                    setStartPoint({ kind: 'map', ...point })
                    resetResult()
                  }}
                />
              </Suspense>
              {startPoint?.kind === 'map' && (
                <span className="route-map-note" role="status">
                  {t('planner.mapPointSet')}
                </span>
              )}
            </>
          )}

          <span className="route-map-note">{t('planner.privacy')}</span>

          {errors.startPoint && (
            <span className="form-error" role="alert">
              {errors.startPoint}
            </span>
          )}
        </fieldset>

        <div className="planner-field">
          <label htmlFor="planTheme">{t('planner.theme')}</label>
          <select
            id="planTheme"
            value={theme?.slug ?? ''}
            onChange={(event) => {
              setSelectedThemeSlug(event.target.value)
              resetResult()
            }}
          >
            {themes.map((item) => (
              <option key={item.id} value={item.slug}>
                {item.name}
              </option>
            ))}
          </select>
        </div>

        <div className="planner-field">
          <label htmlFor="duration">{t('planner.duration')}</label>

          <select
            id="duration"
            value={duration}
            onChange={(event) => {
              setDuration(Number(event.target.value))
              resetResult()
            }}
          >
            {DURATIONS.map((minutes) => (
              <option key={minutes} value={minutes}>
                {t(`planner.durations.${minutes}`)}
              </option>
            ))}
          </select>

          {errors.duration && (
            <span className="form-error">{errors.duration}</span>
          )}
        </div>

        <button
          type="submit"
          className="hero-button"
          disabled={status === 'loading' || isPreparing}
        >
          {t('planner.apply')}
        </button>
      </form>

      {status === 'loading' && (
        <LoadingState>{t('planner.loading')}</LoadingState>
      )}

      {reason && (
        <div className="empty-state" role="alert">
          {reason}
        </div>
      )}

      {status === 'error' && requestError && !reason && (
        <ErrorState error={requestError} onRetry={requestPlan} />
      )}

      {status === 'success' && plan && (
        <PlannedWalk
          plan={plan}
          start={plannedStart}
          themeName={theme?.name ?? ''}
        />
      )}
    </section>
  )
}

export default RoutePlannerForm
