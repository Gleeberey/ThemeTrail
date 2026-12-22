import { forwardRef } from 'react'

import { useFormatters } from '../hooks/useFormatters'
import { hasCoordinates } from '../utils/routeMap'
import DescriptionText from './DescriptionText'
import Icon from './Icon'
import ImageAttribution from './ImageAttribution'

/**
 * One stop in the ordered route list. Selecting it (mouse or keyboard) is
 * synchronised with the map marker by the parent.
 */
const RoutePlaceItem = forwardRef(function RoutePlaceItem(
  { place, leg, stop, mode, selected, onSelect },
  ref,
) {
  const { t, distance, duration, date } = useFormatters()
  const checked = date(place.dataCheckedAt)
  const onMap = hasCoordinates(place)
  const legDistance = leg
    ? (distance(leg.distanceMeters) ?? t('units.meters', { value: 0 }))
    : null
  const legDuration = leg ? duration(leg.durationSeconds / 60) : null

  return (
    <li
      ref={ref}
      id={`stop-${place.id}`}
      className={`route-stop${selected ? ' is-selected' : ''}`}
      aria-current={selected ? 'true' : undefined}
      onClick={(event) => {
        if (onMap && !event.target.closest('a')) onSelect(place.id)
      }}
    >
      <span className="route-stop-number" aria-hidden="true">
        {String(place.number).padStart(2, '0')}
      </span>

      <div className="route-stop-body">
        <h3>
          {onMap ? (
            <button
              type="button"
              className="route-stop-button"
              onClick={(event) => {
                event.stopPropagation()
                onSelect(place.id)
              }}
              aria-label={`${place.number}. ${place.name}`}
            >
              {place.name}
            </button>
          ) : (
            place.name
          )}
        </h3>

        {place.imageUrl && (
          <img
            className="route-stop-image"
            src={place.imageUrl}
            alt={place.imageAlt || place.name}
            loading="lazy"
          />
        )}
        <ImageAttribution attribution={place.imageAttribution} />

        <DescriptionText item={place} text={place.description} />

        <div className="place-address">
          <Icon name="pin" />
          {place.address}
        </div>

        {!onMap && (
          <p className="route-stop-note">{t('common.noCoordinates')}</p>
        )}

        {stop?.finishOnFoot && (
          <p className="route-stop-note route-stop-foot">
            {t('route.footFinish', {
              reason:
                mode === 'driving'
                  ? t('route.noAccess')
                  : t('route.limitedAccess'),
              distance: distance(stop.walkingDistanceMeters) ?? '',
            })}
          </p>
        )}

        {leg && (
          <p className="route-stop-leg">
            <Icon name="arrow" />
            {legDuration
              ? t('route.nextLegWithDuration', {
                  distance: legDistance,
                  duration: legDuration,
                })
              : t('route.nextLeg', { distance: legDistance })}
          </p>
        )}

        {place.sourceUrl && (
          <a
            className="route-stop-source"
            href={place.sourceUrl}
            target="_blank"
            rel="noopener noreferrer"
          >
            {t('common.source')}
          </a>
        )}

        {checked && (
          <p className="route-stop-checked">
            <time dateTime={place.dataCheckedAt}>
              {t('common.dataChecked', { date: checked })}
            </time>
          </p>
        )}
      </div>
    </li>
  )
})

export default RoutePlaceItem
