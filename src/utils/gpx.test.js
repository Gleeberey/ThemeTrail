import { afterEach, describe, expect, it, vi } from 'vitest'

import {
  OSRM_ATTRIBUTION,
  buildGpx,
  downloadGpx,
  escapeXml,
  gpxFileName,
} from './gpx'

const waypoints = [
  { name: 'Cathedral & <Square>', latitude: 54.6858, longitude: 25.2877 },
  { name: 'Gediminas "Tower"', latitude: 54.6867, longitude: 25.2906 },
]

describe('escapeXml', () => {
  it('escapes markup characters and drops illegal control characters', () => {
    expect(escapeXml(`a&b<c>d"e'f`)).toBe('a&amp;b&lt;c&gt;d&quot;e&apos;f')
    expect(escapeXml('x\u0001y\ttab')).toBe('xy\ttab')
    expect(escapeXml(null)).toBe('')
  })
})

describe('buildGpx', () => {
  it('writes metadata, waypoints in order and a track', () => {
    const xml = buildGpx({
      name: 'Old <Town>',
      description: `Walking. ${OSRM_ATTRIBUTION}`,
      waypoints,
      track: [
        [54.6858, 25.2877],
        [54.686, 25.289],
        [54.6867, 25.2906],
      ],
    })

    expect(xml).toContain('<gpx version="1.1"')
    expect(xml).toContain('<name>Old &lt;Town&gt;</name>')
    expect(xml).toContain('Route © FOSSGIS / OSRM, data © OpenStreetMap')
    expect(xml.indexOf('Cathedral &amp; &lt;Square&gt;')).toBeLessThan(
      xml.indexOf('Gediminas &quot;Tower&quot;'),
    )
    expect(xml.match(/<wpt /g)).toHaveLength(2)
    expect(xml.match(/<trkpt /g)).toHaveLength(3)
    expect(xml).toContain('<trkpt lat="54.686" lon="25.289">')
    expect(xml.indexOf('</wpt>')).toBeLessThan(xml.indexOf('<trk>'))
  })

  it('exports waypoints only when there is no real path', () => {
    for (const track of [undefined, [], [[54.6, 25.2]]]) {
      const xml = buildGpx({ name: 'Route', waypoints, track })
      expect(xml).toContain('<wpt ')
      expect(xml).not.toContain('<trk>')
      expect(xml).not.toContain('<trkpt')
      expect(xml).not.toContain('<desc>')
    }
  })
})

describe('gpxFileName', () => {
  it('slugifies the title and appends the mode', () => {
    expect(gpxFileName('Historic Vilnius!', 'walking')).toBe(
      'historic-vilnius-walking.gpx',
    )
    expect(gpxFileName('Исторический Вильнюс', 'cycling')).toBe(
      'исторический-вильнюс-cycling.gpx',
    )
    expect(gpxFileName('???', 'driving')).toBe('route-driving.gpx')
    expect(gpxFileName('Route')).toBe('route.gpx')
  })
})

describe('downloadGpx', () => {
  afterEach(() => vi.restoreAllMocks())

  it('downloads a Blob through an object URL with the given file name', async () => {
    let blob
    URL.createObjectURL = vi.fn((value) => {
      blob = value
      return 'blob:test'
    })
    URL.revokeObjectURL = vi.fn()
    let download
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(
      function () {
        download = this.download
      },
    )

    downloadGpx('a.gpx', '<gpx/>')

    expect(download).toBe('a.gpx')
    expect(blob.type).toBe('application/gpx+xml')
    expect(await blob.text()).toBe('<gpx/>')
    await vi.waitFor(
      () => expect(URL.revokeObjectURL).toHaveBeenCalledWith('blob:test'),
      { timeout: 3000 },
    )
  })
})
