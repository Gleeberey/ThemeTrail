import L from 'leaflet'
import { useTranslation } from 'react-i18next'
import { MapContainer, Marker, TileLayer, useMapEvents } from 'react-leaflet'
// Imported only here so Leaflet and its CSS stay in the lazy map chunk.
import 'leaflet/dist/leaflet.css'
import './RouteMap.css'

const TILE_URL = 'https://tile.openstreetmap.org/{z}/{x}/{y}.png'
const TILE_ATTRIBUTION =
  '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors'

const startIcon = L.divIcon({
  className: 'start-marker',
  html: '<span></span>',
  iconSize: [24, 24],
  iconAnchor: [12, 12],
})

function ClickToPick({ onPick }) {
  useMapEvents({
    click: (event) =>
      onPick({
        latitude: Number(event.latlng.lat.toFixed(6)),
        longitude: Number(event.latlng.lng.toFixed(6)),
      }),
  })
  return null
}

/**
 * Small map of the city: a click (or tap) sets the start of the walk, for
 * example a hotel. The choice stays in the browser until the walk is planned.
 *
 * @param {{ center: [number, number], value: { latitude: number, longitude: number } | null,
 *   onPick: (point: { latitude: number, longitude: number }) => void }} props
 */
function StartPointMap({ center, value, onPick }) {
  const { t } = useTranslation()

  return (
    <div
      className="route-map start-point-map"
      role="region"
      aria-label={t('planner.mapLabel')}
    >
      <MapContainer
        center={value ? [value.latitude, value.longitude] : center}
        zoom={14}
        scrollWheelZoom={false}
        className="route-map-canvas"
      >
        <TileLayer
          url={TILE_URL}
          attribution={TILE_ATTRIBUTION}
          maxZoom={19}
          referrerPolicy="strict-origin-when-cross-origin"
        />
        <ClickToPick onPick={onPick} />
        {value && (
          <Marker
            position={[value.latitude, value.longitude]}
            icon={startIcon}
            title={t('planner.startMarker')}
            keyboard={false}
          />
        )}
      </MapContainer>
    </div>
  )
}

export default StartPointMap
