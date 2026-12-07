// k6 load test for the public catalogue API. Run ONLY against a local or
// dedicated test stack, never against a shared or production server:
//   docker run --rm -i -e BASE_URL=http://host.docker.internal:8090 \
//     -v "$PWD/tests/load:/scripts" grafana/k6:1.5.0 run /scripts/catalog-load.js
//
// Profile: ramp to 50 virtual users browsing the catalogue (cities -> routes of a
// city -> route detail with walking path -> places), plus recommendation requests.
// Thresholds encode the service-level objectives used as the pass/fail gate.

/* global __ENV */
import http from 'k6/http'
import { check, group, sleep } from 'k6'
import { Rate, Trend } from 'k6/metrics'

const BASE_URL = __ENV.BASE_URL || 'http://localhost:8088'

const routeDetail = new Trend('route_detail_duration', true)
const businessErrors = new Rate('business_errors')

export const options = {
  scenarios: {
    browse: {
      executor: 'ramping-vus',
      startVUs: 0,
      stages: [
        { duration: '30s', target: 20 },
        { duration: '1m', target: 50 },
        { duration: '30s', target: 50 },
        { duration: '20s', target: 0 },
      ],
      gracefulRampDown: '10s',
    },
  },
  thresholds: {
    http_req_failed: ['rate<0.01'],
    http_req_duration: ['p(95)<500', 'p(99)<1000'],
    route_detail_duration: ['p(95)<600'],
    business_errors: ['rate<0.01'],
    checks: ['rate>0.99'],
  },
  summaryTrendStats: ['avg', 'min', 'med', 'p(90)', 'p(95)', 'p(99)', 'max'],
}

export function setup() {
  const cities = http.get(`${BASE_URL}/api/cities`).json()
  const themes = http.get(`${BASE_URL}/api/themes`).json()
  if (!Array.isArray(cities) || cities.length === 0) {
    throw new Error(`No cities returned by ${BASE_URL}; is the stack running?`)
  }
  return { cityIds: cities.map((c) => c.id), themeIds: themes.map((t) => t.id) }
}

const pick = (items) => items[Math.floor(Math.random() * items.length)]

export default function ({ cityIds, themeIds }) {
  const cityId = pick(cityIds)

  group('browse catalogue', () => {
    const cities = http.get(`${BASE_URL}/api/cities`, {
      tags: { name: 'GET /api/cities' },
    })
    check(cities, { 'cities 200': (r) => r.status === 200 })

    const routes = http.get(`${BASE_URL}/api/routes?cityId=${cityId}`, {
      tags: { name: 'GET /api/routes?cityId' },
    })
    const ok = check(routes, {
      'routes 200': (r) => r.status === 200,
      'routes belong to the city': (r) =>
        r.status === 200 && r.json().every((route) => route.cityId === cityId),
    })
    businessErrors.add(!ok)
    if (!ok || routes.json().length === 0) return

    const routeId = pick(routes.json()).id
    const detail = http.get(`${BASE_URL}/api/routes/${routeId}`, {
      tags: { name: 'GET /api/routes/{id}' },
    })
    routeDetail.add(detail.timings.duration)
    const detailOk = check(detail, {
      'route detail 200': (r) => r.status === 200,
      'route has ordered places': (r) =>
        r.status === 200 && r.json().places.length >= 2,
    })
    businessErrors.add(!detailOk)

    const places = http.get(`${BASE_URL}/api/places?cityId=${cityId}`, {
      tags: { name: 'GET /api/places?cityId' },
    })
    check(places, { 'places 200': (r) => r.status === 200 })
  })

  sleep(Math.random() * 2 + 1)

  group('recommendations', () => {
    const res = http.post(
      `${BASE_URL}/api/routes/recommendations`,
      JSON.stringify({ cityId, preferredThemeIds: [pick(themeIds)], limit: 5 }),
      {
        headers: { 'Content-Type': 'application/json' },
        tags: { name: 'POST recommendations' },
      },
    )
    const ok = check(res, { 'recommendations 200': (r) => r.status === 200 })
    businessErrors.add(!ok)
  })

  sleep(Math.random() * 2 + 1)
}
