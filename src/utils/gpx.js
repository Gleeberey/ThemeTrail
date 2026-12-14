/**
 * GPX 1.1 export. Pure helpers (string building, file name) plus one small
 * browser helper that triggers the download.
 */

export const OSRM_ATTRIBUTION =
  'Route © FOSSGIS / OSRM, data © OpenStreetMap contributors'

const XML_ESCAPES = {
  '&': '&amp;',
  '<': '&lt;',
  '>': '&gt;',
  '"': '&quot;',
  "'": '&apos;',
}

/** Escapes text for XML and drops characters that are illegal in XML 1.0. */
export function escapeXml(value) {
  return Array.from(String(value ?? ''))
    .filter((char) => {
      const code = char.codePointAt(0)
      return !(
        (code < 0x20 && code !== 0x09 && code !== 0x0a && code !== 0x0d) ||
        code === 0xfffe ||
        code === 0xffff
      )
    })
    .join('')
    .replace(/[&<>"']/g, (char) => XML_ESCAPES[char])
}

/**
 * @param {Object} options
 * @param {string} options.name Route title (or custom route name).
 * @param {string} [options.description] Travel mode and attribution.
 * @param {{ name: string, latitude: number, longitude: number }[]} [options.waypoints]
 *   Stops in visiting order.
 * @param {number[][]} [options.track] [lat, lon] pairs of the drawn line. When
 *   it has fewer than two points no track is written: a straight line
 *   between the stops would pass for a real path.
 * @returns {string}
 */
export function buildGpx({
  name,
  description = '',
  waypoints = [],
  track = [],
}) {
  const lines = [
    '<?xml version="1.0" encoding="UTF-8"?>',
    '<gpx version="1.1" creator="ThemeTrail" xmlns="http://www.topografix.com/GPX/1/1">',
    '  <metadata>',
    `    <name>${escapeXml(name)}</name>`,
  ]
  if (description) lines.push(`    <desc>${escapeXml(description)}</desc>`)
  lines.push('  </metadata>')

  for (const point of waypoints) {
    lines.push(
      `  <wpt lat="${point.latitude}" lon="${point.longitude}">`,
      `    <name>${escapeXml(point.name)}</name>`,
      '  </wpt>',
    )
  }

  if (track.length >= 2) {
    lines.push('  <trk>', `    <name>${escapeXml(name)}</name>`, '    <trkseg>')
    for (const [lat, lon] of track) {
      lines.push(`      <trkpt lat="${lat}" lon="${lon}"></trkpt>`)
    }
    lines.push('    </trkseg>', '  </trk>')
  }

  lines.push('</gpx>', '')
  return lines.join('\n')
}

/** "Historic Vilnius" + "walking" -> "historic-vilnius-walking.gpx". */
export function gpxFileName(name, mode) {
  const slug = (value) =>
    String(value ?? '')
      .normalize('NFC')
      .toLowerCase()
      .replace(/[^\p{L}\p{N}]+/gu, '-')
      .replace(/^-+|-+$/g, '')
  return `${[slug(name) || 'route', slug(mode)].filter(Boolean).join('-')}.gpx`
}

/** Saves the GPX text as a file through a temporary object URL. */
export function downloadGpx(fileName, xml) {
  const blob = new Blob([xml], { type: 'application/gpx+xml' })
  const url = URL.createObjectURL(blob)
  const link = document.createElement('a')
  link.href = url
  link.download = fileName
  link.hidden = true
  document.body.append(link)
  link.click()
  link.remove()
  setTimeout(() => URL.revokeObjectURL(url), 1000)
}
