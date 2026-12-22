import { useEffect, useLayoutEffect, useMemo, useRef } from 'react'
import L from 'leaflet'
import { useTranslation } from 'react-i18next'
import {
  Circle,
  MapContainer,
  Marker,
  Polyline,
  Popup,
  TileLayer,
  useMap,
} from 'react-leaflet'
// Imported only here so Leaflet and its CSS stay in the lazy map chunk.
import 'leaflet/dist/leaflet.css'
import './RouteMap.css'

import { useFullscreen } from '../hooks/useFullscreen'
import { NEAR_ROUTE_METERS, nearestPlace } from '../utils/geo'
import { getBounds, truncateText } from '../utils/routeMap'
import DescriptionText from './DescriptionText'
import ImageAttribution from './ImageAttribution'

const TILE_URL = 'https://tile.openstreetmap.org/{z}/{x}/{y}.png'
const TILE_ATTRIBUTION =
  '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors'

function prefersReducedMotion() {
  return (
    typeof window !== 'undefined' &&
    window.matchMedia?.('(prefers-reduced-motion: reduce)').matches === true
  )
}

const userIcon = L.divIcon({
  className: 'user-marker',
  html: '<span></span>',
  iconSize: [20, 20],
  iconAnchor: [10, 10],
})

const startIcon = L.divIcon({
  className: 'start-marker',
  html: '<span></span>',
  iconSize: [24, 24],
  iconAnchor: [12, 12],
})

const iconCache = new Map()

// Cached so that react-leaflet only swaps the icon of markers whose state changed.
function createNumberIcon(number, selected) {
  const key = `${number}:${selected}`
  if (iconCache.has(key)) return iconCache.get(key)

  const icon = L.divIcon({
    className: `route-marker${selected ? ' is-selected' : ''}`,
    html: `<span>${number}</span>`,
    iconSize: [32, 32],
    iconAnchor: [16, 16],
    popupAnchor: [0, -18],
  })
  iconCache.set(key, icon)
  return icon
}

function labelMarker(marker, place, t) {
  marker
    ?.getElement()
    ?.setAttribute(
      'aria-label',
      t('map.marker', { number: place.number, name: place.name }),
    )
}

function labelUser(marker, t) {
  const element = marker?.getElement()
  element?.setAttribute('role', 'img')
  element?.setAttribute('aria-label', t('geo.userLocation'))
}

/** Fits the map to all stops and the drawn line whenever they change. */
function FitBounds({ positions }) {
  const map = useMap()
  const key = JSON.stringify(positions)

  useEffect(() => {
    const bounds = getBounds(JSON.parse(key))
    if (bounds) {
      map.fitBounds(bounds, { padding: [32, 32], maxZoom: 16, animate: false })
    }
  }, [map, key])

  return null
}

/** Hands the Leaflet map to the parent (for invalidateSize after resizing). */
function MapHandle({ mapRef }) {
  const map = useMap()

  useEffect(() => {
    mapRef.current = map
    return () => {
      mapRef.current = null
    }
  }, [map, mapRef])

  return null
}

/** Opens the popup of the selected place and moves the view to it. */
function SelectionSync({ places, selectedId, markerRefs }) {
  const map = useMap()

  useEffect(() => {
    if (selectedId == null) return
    const place = places.find((p) => p.id === selectedId)
    const marker = markerRefs.current.get(selectedId)
    if (!place || !marker) return

    const target = [place.latitude, place.longitude]
    const zoom = Math.max(map.getZoom(), 15)
    if (prefersReducedMotion()) {
      map.setView(target, zoom, { animate: false })
      marker.openPopup()
      return undefined
    }

    map.flyTo(target, zoom, { duration: 0.6 })
    marker.openPopup()
    // The card opens while the map is still flying, so its auto-pan is undone when
    // the flight centres the marker. A flight always ends with zoomend (an auto-pan
    // does not): place the card again then, so it fits inside the map.
    const settle = () => {
      if (marker.isPopupOpen()) marker.getPopup()?.update()
    }
    map.once('zoomend', settle)
    return () => {
      map.off('zoomend', settle)
    }
  }, [map, places, selectedId, markerRefs])

  return null
}

// Space kept free around an open place card when the map pans to show it: the top
// band holds the full-screen button, the bottom band keeps the marker visible.
const POPUP_PADDING_TOP_LEFT = [16, 64]
const POPUP_PADDING_BOTTOM_RIGHT = [16, 48]

function PlacePopup({ place }) {
  const { t } = useTranslation()

  return (
    <div className="route-popup">
      <strong className="route-popup-title">
        {place.number}. {place.name}
      </strong>
      {place.address && (
        <div className="route-popup-address">{place.address}</div>
      )}
      {place.imageUrl && (
        <img
          className="route-popup-image"
          src={place.imageUrl}
          alt={place.imageAlt || place.name}
          loading="lazy"
        />
      )}
      <ImageAttribution attribution={place.imageAttribution} />
      <DescriptionText item={place} text={truncateText(place.description)} />
      {place.sourceUrl && (
        <a href={place.sourceUrl} target="_blank" rel="noopener noreferrer">
          {t('common.source')}
        </a>
      )}
    </div>
  )
}

/**
 * @param {Object} props
 * @param {Array} props.places Mappable places (with `number`) in visit order.
 * @param {{ kind: string, positions: number[][] }} props.line
 * @param {{ placeId: number, positions: number[][], meters: number }[]} [props.footLinks]
 *   Straight "finish on foot" links from the network to a place.
 * @param {{ lat: number, lon: number, accuracy: number } | null} [props.userPosition]
 * @param {{ latitude: number, longitude: number } | null} [props.start]
 *   Start of a planned walk, drawn as its own marker.
 * @param {number | null} props.selectedId
 * @param {(id: number | null) => void} props.onSelect
 */
function RouteMap({
  places,
  line,
  footLinks = [],
  userPosition = null,
  start = null,
  selectedId,
  onSelect,
}) {
  const { t } = useTranslation()
  const markerRefs = useRef(new Map())
  const selectedRef = useRef(selectedId)
  const reducedMotion = prefersReducedMotion()
  const containerRef = useRef(null)
  const toggleRef = useRef(null)
  const mapRef = useRef(null)
  const fullscreen = useFullscreen(containerRef)
  const wasActive = useRef(false)

  // The container changed size: Leaflet must re-measure it. Focus stays on
  // the toggle (the browser may move it when fullscreen is left with Escape).
  useEffect(() => {
    if (wasActive.current === fullscreen.active) return
    wasActive.current = fullscreen.active
    mapRef.current?.invalidateSize()
    toggleRef.current?.focus()
    const timer = setTimeout(() => mapRef.current?.invalidateSize(), 250)
    return () => clearTimeout(timer)
  }, [fullscreen.active])

  // Layout effect: must be current before SelectionSync opens a popup, whose
  // popupclose handler of the previous marker reads this ref.
  useLayoutEffect(() => {
    selectedRef.current = selectedId
  }, [selectedId])

  // Leaflet creates marker elements itself; give them an accessible name.
  // MapContainer renders its children only after its own state update, so on
  // the first load the markers do not exist yet when this effect runs: the
  // marker `add` handler below labels them, this effect keeps labels current.
  useEffect(() => {
    for (const place of places) {
      labelMarker(markerRefs.current.get(place.id), place, t)
    }
  })

  const userNearby = useMemo(() => {
    const nearest = nearestPlace(userPosition, places)
    return nearest !== null && nearest.distance <= NEAR_ROUTE_METERS
  }, [userPosition, places])

  const boundsPositions = useMemo(
    () => [
      ...places.map((p) => [p.latitude, p.longitude]),
      ...(line.kind === 'path' ? line.positions : []),
      ...footLinks.flatMap((link) => link.positions),
      ...(userNearby ? [[userPosition.lat, userPosition.lon]] : []),
      ...(start ? [[start.latitude, start.longitude]] : []),
    ],
    [places, line, footLinks, userNearby, userPosition, start],
  )

  return (
    <div
      ref={containerRef}
      className={`route-map${fullscreen.expanded ? ' is-expanded' : ''}`}
      role="region"
      aria-label={t('map.label')}
    >
      <button
        ref={toggleRef}
        type="button"
        className="map-fullscreen-toggle"
        aria-pressed={fullscreen.active}
        onClick={fullscreen.toggle}
      >
        {fullscreen.active ? t('map.exitFullscreen') : t('map.fullscreen')}
      </button>
      <MapContainer
        center={[places[0].latitude, places[0].longitude]}
        zoom={14}
        scrollWheelZoom={false}
        zoomAnimation={!reducedMotion}
        markerZoomAnimation={!reducedMotion}
        fadeAnimation={!reducedMotion}
        className="route-map-canvas"
      >
        {/* The OSM tile usage policy requires a Referer; the site sends
            Referrer-Policy: no-referrer, so tiles opt in to sending the origin only. */}
        <TileLayer
          url={TILE_URL}
          attribution={TILE_ATTRIBUTION}
          maxZoom={19}
          referrerPolicy="strict-origin-when-cross-origin"
        />
        <MapHandle mapRef={mapRef} />
        <FitBounds positions={boundsPositions} />

        {line.kind !== 'none' && (
          <Polyline
            positions={line.positions}
            pathOptions={
              line.kind === 'path'
                ? { color: '#2f6f4f', weight: 5, opacity: 0.85 }
                : {
                    color: '#6b7a6f',
                    weight: 3,
                    opacity: 0.8,
                    dashArray: '8 8',
                  }
            }
            className={`route-line-${line.kind}`}
          />
        )}

        {footLinks.map((link) => (
          <Polyline
            key={`foot-${link.placeId}`}
            positions={link.positions}
            pathOptions={{
              color: '#a0662f',
              weight: 3,
              opacity: 0.9,
              dashArray: '4 6',
            }}
            className="route-line-foot"
          />
        ))}

        {places.map((place) => (
          <Marker
            key={place.id}
            position={[place.latitude, place.longitude]}
            icon={createNumberIcon(place.number, place.id === selectedId)}
            title={`${place.number}. ${place.name}`}
            ref={(marker) => {
              if (marker) markerRefs.current.set(place.id, marker)
              else markerRefs.current.delete(place.id)
            }}
            eventHandlers={{
              add: (event) => labelMarker(event.target, place, t),
              click: () => onSelect(place.id),
              popupclose: () => {
                if (selectedRef.current === place.id) onSelect(null)
              },
            }}
          >
            <Popup
              maxWidth={260}
              minWidth={200}
              autoPanPaddingTopLeft={POPUP_PADDING_TOP_LEFT}
              autoPanPaddingBottomRight={POPUP_PADDING_BOTTOM_RIGHT}
            >
              <PlacePopup place={place} />
            </Popup>
          </Marker>
        ))}

        {start && (
          <Marker
            position={[start.latitude, start.longitude]}
            icon={startIcon}
            title={t('planner.startMarker')}
            keyboard={false}
            zIndexOffset={900}
            eventHandlers={{
              add: (event) => {
                const element = event.target.getElement()
                element?.setAttribute('role', 'img')
                element?.setAttribute('aria-label', t('planner.startMarker'))
              },
            }}
          />
        )}

        {userPosition && (
          <>
            {userPosition.accuracy > 0 && (
              <Circle
                center={[userPosition.lat, userPosition.lon]}
                radius={userPosition.accuracy}
                pathOptions={{
                  color: '#1d4ed8',
                  weight: 1,
                  fillOpacity: 0.12,
                }}
                interactive={false}
                className="user-accuracy"
              />
            )}
            <Marker
              position={[userPosition.lat, userPosition.lon]}
              icon={userIcon}
              title={t('geo.userLocation')}
              keyboard={false}
              zIndexOffset={1000}
              eventHandlers={{
                add: (event) => labelUser(event.target, t),
              }}
            />
          </>
        )}

        <SelectionSync
          places={places}
          selectedId={selectedId}
          markerRefs={markerRefs}
        />
      </MapContainer>
    </div>
  )
}

export default RouteMap
