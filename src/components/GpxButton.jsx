import { useTranslation } from 'react-i18next'

import { buildGpx, downloadGpx, gpxFileName } from '../utils/gpx'

/**
 * "Download GPX" button. `track` must be the line actually shown on the map;
 * without it only the waypoints are exported.
 */
function GpxButton({
  name,
  mode,
  description,
  places,
  track = [],
  className = 'action-button',
}) {
  const { t } = useTranslation()

  const handleClick = () => {
    const xml = buildGpx({
      name,
      description,
      waypoints: places.map((place) => ({
        name: place.name,
        latitude: place.latitude,
        longitude: place.longitude,
      })),
      track,
    })
    downloadGpx(gpxFileName(name, mode), xml)
  }

  return (
    <button
      type="button"
      className={className}
      disabled={places.length === 0}
      onClick={handleClick}
    >
      {t('gpx.download')}
    </button>
  )
}

export default GpxButton
