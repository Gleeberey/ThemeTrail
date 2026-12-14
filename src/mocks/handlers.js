import { HttpResponse, http, delay } from 'msw'

import { cities, problemDetails, routePaths, routes, themes } from './fixtures'

// Delay only matters for the browser demo; tests run with no delay.
const MOCK_DELAY = import.meta.env.MODE === 'test' ? 0 : 400

function problem(status, message, errors) {
  return HttpResponse.json(problemDetails(status, message, errors), {
    status,
    headers: { 'Content-Type': 'application/problem+json' },
  })
}

function sortRoutes(list, sort) {
  if (sort === 'title') {
    return [...list].sort((a, b) => a.title.localeCompare(b.title, 'ru'))
  }

  if (sort === 'title-desc') {
    return [...list].sort((a, b) => b.title.localeCompare(a.title, 'ru'))
  }

  return [...list].sort((a, b) => a.id - b.id)
}

const MODE_SPEED_KMH = { walking: 4.5, cycling: 15, driving: 30 }

function distanceMeters([lat1, lon1], [lat2, lon2]) {
  const rad = Math.PI / 180
  const a =
    Math.sin(((lat2 - lat1) * rad) / 2) ** 2 +
    Math.cos(lat1 * rad) *
      Math.cos(lat2 * rad) *
      Math.sin(((lon2 - lon1) * rad) / 2) ** 2
  return 2 * 6371000 * Math.asin(Math.sqrt(a))
}

/**
 * Demo directions: the stored walking path for walking, otherwise the stops
 * themselves. Driving marks the second stop as "finish on foot" so the
 * pedestrian-zone hint can be seen without a backend.
 */
function mockDirections(route, mode) {
  const stops = [...route.places]
    .filter((p) => p.latitude != null && p.longitude != null)
    .sort((a, b) => a.visitOrder - b.visitOrder)
  const points = stops.map((p) => [p.latitude, p.longitude])
  const legs = stops.slice(1).map((to, i) => {
    const meters = Math.round(distanceMeters(points[i], points[i + 1]) * 1.3)
    return {
      fromPlaceId: stops[i].id,
      toPlaceId: to.id,
      distanceMeters: meters,
      durationSeconds: Math.round(
        meters / ((MODE_SPEED_KMH[mode] * 1000) / 3600),
      ),
    }
  })
  const walkingPath = routePaths[route.id]?.coordinates
  return {
    routeId: route.id,
    mode,
    distanceMeters: legs.reduce((sum, leg) => sum + leg.distanceMeters, 0),
    durationSeconds: legs.reduce((sum, leg) => sum + leg.durationSeconds, 0),
    coordinates: mode === 'walking' && walkingPath ? walkingPath : points,
    legs,
    stops: stops.map((p, i) => {
      const foot = mode === 'driving' && i === 1
      return {
        placeId: p.id,
        order: i + 1,
        accessPoint: foot ? [p.latitude + 0.001, p.longitude] : points[i],
        walkingDistanceMeters: foot ? 111 : 0,
        finishOnFoot: foot,
      }
    }),
    skippedPlaces: route.places.length - stops.length,
    trafficAware: false,
    provider: 'FOSSGIS OSRM',
    attribution: 'Routing © FOSSGIS / OSRM, data © OpenStreetMap contributors',
  }
}

// Every place of the catalogue with its city, like GET /api/places.
const allPlaces = routes.flatMap((route) =>
  route.places.map((place) => ({
    ...place,
    cityId: route.cityId,
    cityName: route.cityName,
  })),
)

function validateBuilderRequest(url) {
  const mode = url.searchParams.get('mode') ?? 'walking'
  const raw = url.searchParams.get('ids') ?? ''
  const ids = raw
    .split(',')
    .map((part) => (/^\d+$/.test(part) ? Number(part) : NaN))
  const errors = {}

  if (!(mode in MODE_SPEED_KMH)) {
    errors.mode = ['mode must be one of: walking, cycling, driving.']
  }
  if (ids.some((id) => !Number.isSafeInteger(id) || id < 1)) {
    errors.ids = ['ids must be a comma-separated list of positive integers.']
  } else if (ids.length < 2 || ids.length > 12) {
    errors.ids = ['Between 2 and 12 places are required.']
  } else if (new Set(ids).size !== ids.length) {
    errors.ids = ['Places must not repeat.']
  }

  return { mode, ids, errors }
}

export const handlers = [
  http.get('*/api/cities', async () => {
    await delay(MOCK_DELAY)
    return HttpResponse.json(cities)
  }),

  http.get('*/api/themes', async () => {
    await delay(MOCK_DELAY)
    return HttpResponse.json(themes)
  }),

  http.get('*/api/themes/:slug', async ({ params }) => {
    await delay(MOCK_DELAY)

    const theme = themes.find((item) => item.slug === params.slug)
    return theme ? HttpResponse.json(theme) : problem(404, 'Theme not found')
  }),

  http.get('*/api/routes', async ({ request }) => {
    await delay(MOCK_DELAY)

    const url = new URL(request.url)
    const cityId = url.searchParams.get('cityId')
    const themeId = url.searchParams.get('themeId')
    const search = url.searchParams.get('search')?.trim().toLowerCase()
    const sort = url.searchParams.get('sort')

    if (sort && !['id', 'title', 'title-desc'].includes(sort)) {
      return problem(400, 'One or more validation errors occurred.', {
        Sort: ['Sort must be one of: id, title, title-desc.'],
      })
    }

    const filtered = routes.filter(
      (route) =>
        (!cityId || route.cityId === Number(cityId)) &&
        (!themeId || route.themeId === Number(themeId)) &&
        (!search ||
          [
            route.title,
            route.subtitle,
            route.description,
            ...route.places.map((p) => p.name),
          ]
            .join(' ')
            .toLowerCase()
            .includes(search)),
    )

    return HttpResponse.json(sortRoutes(filtered, sort))
  }),

  // Registered before /api/routes/:id so "recommendations" is not an id.
  http.post('*/api/routes/recommendations', async ({ request }) => {
    await delay(MOCK_DELAY)

    const { cityId, preferredThemeIds, limit = 5 } = await request.json()
    const errors = {}

    if (!Array.isArray(preferredThemeIds) || preferredThemeIds.length === 0) {
      errors.PreferredThemeIds = [
        'The field PreferredThemeIds must be a string or array type with a minimum length of 1.',
      ]
    } else if (preferredThemeIds.length > 10) {
      errors.PreferredThemeIds = ['At most 10 themes are allowed.']
    }

    if (!Number.isInteger(limit) || limit < 1 || limit > 20) {
      errors.Limit = ['The field Limit must be between 1 and 20.']
    }

    if (Object.keys(errors).length > 0) {
      return problem(400, 'One or more validation errors occurred.', errors)
    }

    const recommendations = []

    preferredThemeIds.forEach((themeId, index) => {
      routes
        .filter((route) => route.cityId === cityId && route.themeId === themeId)
        .forEach((route) =>
          recommendations.push({ preferenceRank: index + 1, route }),
        )
    })

    return HttpResponse.json(recommendations.slice(0, limit))
  }),

  // The mock API has no weather source. Answering 503 keeps the demo honest:
  // the widget shows its "unavailable" state instead of invented weather.
  // Tests that need a forecast override this handler with weatherFixture.
  http.get('*/api/weather', async () => {
    await delay(MOCK_DELAY)
    return problem(503, 'Weather data are temporarily unavailable.')
  }),

  http.get('*/api/places', async ({ request }) => {
    await delay(MOCK_DELAY)

    const cityId = new URL(request.url).searchParams.get('cityId')
    return HttpResponse.json(
      allPlaces.filter((place) => !cityId || place.cityId === Number(cityId)),
    )
  }),

  // Registered before /api/places/:id so "directions" is not an id.
  http.get('*/api/places/directions', async ({ request }) => {
    await delay(MOCK_DELAY)

    const { mode, ids, errors } = validateBuilderRequest(new URL(request.url))
    if (Object.keys(errors).length > 0) {
      return problem(400, 'One or more validation errors occurred.', errors)
    }

    const stops = ids.map((id) => allPlaces.find((place) => place.id === id))
    if (stops.some((place) => !place)) return problem(404, 'Place not found')
    if (new Set(stops.map((place) => place.cityId)).size > 1) {
      return problem(422, 'Places belong to different cities.')
    }
    if (stops.some((place) => place.latitude == null)) {
      return problem(422, 'Some places have no coordinates.')
    }

    return HttpResponse.json({
      ...mockDirections(
        {
          id: null,
          places: stops.map((place, index) => ({
            ...place,
            visitOrder: index + 1,
          })),
        },
        mode,
      ),
      routeId: null,
    })
  }),

  http.get('*/api/places/:id', async ({ params }) => {
    await delay(MOCK_DELAY)

    const place = allPlaces.find((item) => String(item.id) === params.id)
    return place ? HttpResponse.json(place) : problem(404, 'Place not found')
  }),

  http.get('*/api/routes/:id/directions', async ({ params, request }) => {
    await delay(MOCK_DELAY)

    const mode = new URL(request.url).searchParams.get('mode') ?? 'walking'
    if (!(mode in MODE_SPEED_KMH)) {
      return problem(400, 'One or more validation errors occurred.', {
        mode: ['mode must be one of: walking, cycling, driving.'],
      })
    }
    const route = routes.find((item) => String(item.id) === params.id)
    if (!route) return problem(404, 'Route not found')
    // Like the catalog: a route without a stored walking path stands for a
    // route whose walking directions could not be computed.
    if (mode === 'walking' && !routePaths[route.id]) {
      return problem(503, 'Directions are temporarily unavailable.')
    }
    return HttpResponse.json(mockDirections(route, mode))
  }),

  http.get('*/api/routes/:id', async ({ params }) => {
    await delay(MOCK_DELAY)

    const route = routes.find((item) => String(item.id) === params.id)
    return route
      ? HttpResponse.json({ ...route, path: routePaths[route.id] ?? null })
      : problem(404, 'Route not found')
  }),
]
