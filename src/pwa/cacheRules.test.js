import { describe, expect, it } from 'vitest'

import { isOfflineCatalogRequest } from './cacheRules'

const request = (path, sameOrigin = true) => ({
  url: new URL(path, 'https://themetrail.example'),
  sameOrigin,
})

describe('isOfflineCatalogRequest', () => {
  it.each([
    '/api/cities',
    '/api/themes?lang=en',
    '/api/routes?cityId=1&lang=de',
    '/api/routes/12',
    '/api/places?cityId=3',
    '/api/places/140',
  ])('keeps catalogue reads for offline use: %s', (path) => {
    expect(isOfflineCatalogRequest(request(path))).toBe(true)
  })

  it.each([
    '/api/weather?cityId=1',
    '/api/routes/12/directions?mode=bike',
    '/api/places/directions?ids=1,2&mode=foot',
    '/api/routes/plan',
    '/api/routes/recommendations',
    '/api/admin/catalog/1/refresh',
    '/health/ready',
    '/api/citiesX',
  ])('leaves live features to the network: %s', (path) => {
    expect(isOfflineCatalogRequest(request(path))).toBe(false)
  })

  it('ignores other origins', () => {
    expect(isOfflineCatalogRequest(request('/api/cities', false))).toBe(false)
  })

  it('is self-contained, because Workbox copies its source into the service worker', () => {
    const source = isOfflineCatalogRequest.toString()
    // The only names it may use are its parameters and built-ins.
    expect(source).not.toMatch(/import|require\(/)
    const run = new Function(`return (${source})`)()
    expect(run(request('/api/routes/1'))).toBe(true)
  })
})
