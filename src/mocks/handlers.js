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

  http.get('*/api/routes/:id', async ({ params }) => {
    await delay(MOCK_DELAY)

    const route = routes.find((item) => String(item.id) === params.id)
    return route
      ? HttpResponse.json({ ...route, path: routePaths[route.id] ?? null })
      : problem(404, 'Route not found')
  }),
]
