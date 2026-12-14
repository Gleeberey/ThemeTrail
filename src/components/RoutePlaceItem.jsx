import { forwardRef } from 'react'

import {
  formatDistance,
  formatDuration,
  hasCoordinates,
} from '../utils/routeMap'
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
  const onMap = hasCoordinates(place)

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

        <p>{place.description}</p>

        <div className="place-address">
          <Icon name="pin" />
          {place.address}
        </div>

        {!onMap && <p className="route-stop-note">нет координат</p>}

        {stop?.finishOnFoot && (
          <p className="route-stop-note route-stop-foot">
            {mode === 'driving'
              ? 'Подъезда к месту нет'
              : 'Подъезд к месту ограничен'}
            : последние ~{formatDistance(stop.walkingDistanceMeters)} пешком (по
            прямой).
          </p>
        )}

        {leg && (
          <p className="route-stop-leg">
            <Icon name="arrow" />
            До следующей точки: {formatDistance(leg.distanceMeters) ?? '0 м'}
            {formatDuration(leg.durationSeconds / 60) &&
              `, ~${formatDuration(leg.durationSeconds / 60)}`}
          </p>
        )}

        {place.sourceUrl && (
          <a
            className="route-stop-source"
            href={place.sourceUrl}
            target="_blank"
            rel="noopener noreferrer"
          >
            Источник
          </a>
        )}
      </div>
    </li>
  )
})

export default RoutePlaceItem
