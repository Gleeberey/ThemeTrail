import { lazy, Suspense, useMemo, useState } from 'react'
import { Link } from 'react-router-dom'

import GpxButton from './GpxButton'
import LoadingState from './LoadingState'
import ShareControl from './ShareControl'
import { useFormatters } from '../hooks/useFormatters'
import { buildBuilderPath } from '../utils/builder'
import { pluralizePlaces } from '../utils/cityNames'
import { OSRM_ATTRIBUTION } from '../utils/gpx'
import { hasCoordinates, sanitizePathCoordinates } from '../utils/routeMap'

// Leaflet loads only when a walk has been planned.
const RouteMap = lazy(() => import('./RouteMap'))

const NO_LINE = { kind: 'none', positions: [] }

/**
 * A walk planned by the API: summary (walking time and total time shown
 * apart), the map with the start, the stops and the walking line, and the
 * actions: open in the route builder, share a link, download GPX. The link and
 * the builder get only the place ids, never the start point.
 *
 * @param {{ plan: any, start: { latitude: number, longitude: number },
 *   themeName: string }} props
 */
function PlannedWalk({ plan, start, themeName }) {
  const {
    t,
    distance: formatDistance,
    duration: formatDuration,
  } = useFormatters()
  const [selectedId, setSelectedId] = useState(null)
  const [feedback, setFeedback] = useState('')

  const stops = useMemo(
    () =>
      plan.stops
        .map((stop) => ({ ...stop.place, number: stop.order, leg: stop }))
        .filter(hasCoordinates),
    [plan],
  )
  const path = sanitizePathCoordinates(plan.coordinates)
  const line = path.length >= 2 ? { kind: 'path', positions: path } : NO_LINE
  const ids = stops.map((stop) => stop.id)
  const builderPath = buildBuilderPath(ids, 'walking')
  const shareUrl = `${window.location.origin}${builderPath}`
  const minutes = (value) =>
    formatDuration(value) ?? t('units.minutes', { value: 0 })
  const gpxName = t('planner.gpxName', { theme: themeName })

  return (
    <div className="planner-results planned-walk">
      <h3>{t('planner.results')}</h3>

      <p className="planned-walk-summary" role="status">
        <strong>
          {t('planner.summary', {
            places: pluralizePlaces(t, stops.length),
            walking: minutes(plan.walkingMinutes),
            total: minutes(plan.totalMinutes),
            budget: minutes(plan.budgetMinutes),
          })}
        </strong>{' '}
        {formatDistance(plan.distanceMeters) &&
          t('planner.distance', {
            distance: formatDistance(plan.distanceMeters),
          })}
      </p>
      <p className="route-map-note">
        {t('planner.totalExplained', {
          walking: minutes(plan.walkingMinutes),
          stops: minutes(plan.stopMinutes),
          perStop: plan.minutesPerStop,
        })}
      </p>

      {plan.approximate && (
        <p className="route-map-note route-map-note-warning" role="status">
          {t('planner.approximate')}
        </p>
      )}
      {!plan.approximate && line.kind === 'none' && (
        <p className="route-map-note route-map-note-warning" role="status">
          {t('planner.lineUnavailable')}
        </p>
      )}
      {plan.notice === 'time-left' && (
        <p className="route-map-note" role="status">
          {t('planner.timeLeft', {
            minutes: plan.budgetMinutes - plan.totalMinutes,
          })}
        </p>
      )}
      {plan.notice === 'places-left' && (
        <p className="route-map-note" role="status">
          {t('planner.placesLeft', {
            count: plan.candidateCount - stops.length,
          })}
        </p>
      )}

      <div className="planned-walk-layout">
        <ol className="planned-walk-stops" aria-label={t('planner.stopsLabel')}>
          <li className="planned-walk-start">
            <span className="route-stop-number" aria-hidden="true">
              {t('planner.startShort')}
            </span>
            <strong>{t('planner.startMarker')}</strong>
          </li>
          {stops.map((stop) => (
            <li key={stop.id}>
              <span className="route-stop-number" aria-hidden="true">
                {String(stop.number).padStart(2, '0')}
              </span>
              <div>
                <button
                  type="button"
                  className="link-button"
                  onClick={() => setSelectedId(stop.id)}
                >
                  {stop.name}
                </button>
                <span className="builder-leg">
                  {t('planner.leg', {
                    walking: minutes(stop.leg.walkingSecondsFromPrevious / 60),
                    distance:
                      formatDistance(stop.leg.distanceMetersFromPrevious) ??
                      t('units.meters', { value: 0 }),
                    stay: plan.minutesPerStop,
                  })}
                </span>
              </div>
            </li>
          ))}
        </ol>

        <div className="planned-walk-map">
          <Suspense
            fallback={<LoadingState>{t('route.loadingMap')}</LoadingState>}
          >
            <RouteMap
              places={stops}
              line={line}
              start={start}
              selectedId={selectedId}
              onSelect={setSelectedId}
            />
          </Suspense>
          {line.kind === 'path' && (
            <p className="route-map-note">{plan.attribution}</p>
          )}
        </div>
      </div>

      <div className="builder-share planned-walk-actions">
        <Link to={builderPath} className="builder-button">
          {t('planner.openInBuilder')}
        </Link>
        <ShareControl
          url={shareUrl}
          title={gpxName}
          label={t('builder.copyLink')}
          className="builder-button builder-button-quiet"
          useNativeShare={false}
          onStatus={setFeedback}
        />
        <GpxButton
          name={gpxName}
          mode="walking"
          description={
            line.kind === 'path'
              ? `${t('route.modeName.walking')}. ${plan.attribution || OSRM_ATTRIBUTION}`
              : t('route.modeName.walking')
          }
          places={stops}
          track={line.positions}
          className="builder-button builder-button-quiet"
        />
      </div>
      <p className="route-map-note">{t('planner.shareNote')}</p>
      {feedback && (
        <p className="builder-feedback" role="status">
          {feedback}
        </p>
      )}
    </div>
  )
}

export default PlannedWalk
