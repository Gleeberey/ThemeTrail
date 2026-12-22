import { themes as prototypeThemes } from '../data/places'
import { rigaRoutes } from './rigaRoutes'

/**
 * Fixtures shaped like the real ASP.NET Core API responses. They are built
 * from the prototype content so that mocks and the seeded database agree.
 */

export const cities = [
  { id: 1, name: 'Vilnius', countryCode: 'LT' },
  // Riga carries the profile returned by the real API (GET /api/cities);
  // Vilnius has none, so the home page falls back to the route cover.
  {
    id: 2,
    name: 'Riga',
    countryCode: 'LV',
    nameRu: 'Рига',
    description:
      'Столица Латвии на берегу Даугавы близ Балтийского моря, основанная в 1201 году. Старая Рига сохранила застройку ганзейского города, а кварталы вокруг улицы Альберта образуют один из крупнейших в Европе ансамблей югендстиля.',
    latitude: 56.9475,
    longitude: 24.106944,
    imageUrl:
      'https://thumb.wikimedia.org/wikipedia/commons/thumb/2/2b/Vistas_desde_la_iglesia_de_San_Pedro%2C_Riga%2C_Letonia%2C_2012-08-07%2C_DD_12.JPG/960px-Vistas_desde_la_iglesia_de_San_Pedro%2C_Riga%2C_Letonia%2C_2012-08-07%2C_DD_12.JPG',
    imageAttribution: {
      author: 'Diego Delso',
      license: 'CC BY-SA 3.0',
      licenseUrl: 'https://creativecommons.org/licenses/by-sa/3.0',
      sourceUrl:
        'https://commons.wikimedia.org/wiki/File:Vistas_desde_la_iglesia_de_San_Pedro,_Riga,_Letonia,_2012-08-07,_DD_12.JPG',
    },
  },
]

// Theme names as the API returns them (themes are shared by all cities).
const THEME_NAMES = {
  history: 'История',
  architecture: 'Архитектура',
  heritage: 'Наследие и память',
}

export const themes = prototypeThemes.map((theme, index) => ({
  id: index + 1,
  slug: theme.id,
  name: THEME_NAMES[theme.id] ?? theme.title,
  description: theme.subtitle,
  icon: theme.icon,
}))

let nextPlaceId = 1

// Approximate WGS84 coordinates [lat, lon] of the prototype places, in the
// same order as src/data/places.js (mock data only, not survey-grade).
const placeCoordinates = {
  history: [
    [54.6857, 25.2879],
    [54.6868, 25.2907],
    [54.6823, 25.2874],
    [54.6812, 25.2937],
  ],
  architecture: [
    [54.6813, 25.2778],
    [54.6828, 25.2706],
    [54.6815, 25.2681],
    [54.7098, 25.2967],
  ],
  heritage: [
    [54.6788, 25.276],
    [54.677, 25.2762],
    [54.6783, 25.2851],
    [54.6781, 25.2862],
  ],
}

// Sample attribution in the shape of the real API (fake authors, mock data).
const sampleAttribution = (author) => ({
  author,
  license: 'CC BY-SA 4.0',
  licenseUrl: 'https://creativecommons.org/licenses/by-sa/4.0/',
  sourceUrl: 'https://commons.wikimedia.org/wiki/File:Example.jpg',
})

export const routes = prototypeThemes.map((theme, index) => ({
  id: index + 1,
  cityId: 1,
  cityName: 'Vilnius',
  themeId: index + 1,
  themeSlug: theme.id,
  slug: theme.id,
  title: theme.title,
  subtitle: theme.subtitle,
  description: theme.intro,
  icon: theme.icon,
  imageUrl: theme.image,
  durationMinutes: null,
  distanceMeters: null,
  imageAttribution: null,
  path: null,
  places: theme.places.map((place, placeIndex) => ({
    id: nextPlaceId++,
    name: place.name,
    description: place.description,
    address: place.address,
    imageUrl: place.image,
    imageAlt: place.alt,
    latitude: placeCoordinates[theme.id]?.[placeIndex]?.[0] ?? null,
    longitude: placeCoordinates[theme.id]?.[placeIndex]?.[1] ?? null,
    visitOrder: placeIndex + 1,
    sourceUrl: 'https://www.openstreetmap.org/',
    wikidataId: null,
    // Mock fetch date for most places; the last one has none, like a place the importer does not manage.
    dataCheckedAt: placeIndex < 3 ? '2026-12-09T15:41:58.332911+00:00' : null,
    imageAttribution:
      placeIndex < 2
        ? sampleAttribution(`Mock Author ${placeIndex + 1}`)
        : null,
  })),
}))

// Sample catalogue statistics so the distance and duration filters have data.
// The first route has none in the list (its stats come with the detail path).
Object.assign(routes[1], { distanceMeters: 3200, durationMinutes: 60 })
Object.assign(routes[2], { distanceMeters: 5400, durationMinutes: 100 })

// Second city (real catalogue snapshot) so the city switch works in mock mode.
const themeIdBySlug = Object.fromEntries(themes.map((t) => [t.slug, t.id]))

routes.push(
  ...rigaRoutes.map((route, index) => ({
    id: prototypeThemes.length + index + 1,
    cityId: 2,
    cityName: 'Riga',
    themeId: themeIdBySlug[route.themeSlug],
    slug: route.themeSlug,
    durationMinutes: null,
    distanceMeters: null,
    path: null,
    ...route,
    places: route.places.map((place) => ({ id: nextPlaceId++, ...place })),
  })),
)

/**
 * Sample walking path for the first route, served only by the detail endpoint
 * (list responses carry `path: null`, like the real API). The other routes
 * have no path so the approximate-line fallback stays visible in mock mode.
 */
export const routePaths = {
  1: {
    coordinates: [
      [54.6857, 25.2879],
      [54.6862, 25.2893],
      [54.6868, 25.2907],
      [54.6853, 25.2898],
      [54.6836, 25.2884],
      [54.6823, 25.2874],
      [54.6819, 25.2905],
      [54.6815, 25.2922],
      [54.6812, 25.2937],
    ],
    distanceMeters: 1480,
    durationMinutes: 22,
    source: 'osrm-foot',
    attribution: 'Routing © FOSSGIS / OSRM, data © OpenStreetMap contributors',
  },
}

/** Builds an RFC 9457 problem details body like the real API does. */
/**
 * Test double with the exact shape of GET /api/weather. The values are test
 * data, not a forecast; the default mock handler never serves them.
 */
export function weatherFixture(cityId, overrides = {}) {
  return {
    cityId,
    timezone: 'Europe/Vilnius',
    utcOffsetSeconds: 7200,
    current: {
      time: '2026-12-09T17:00',
      temperature: -3.4,
      apparentTemperature: -7.6,
      precipitationProbability: 20,
      windSpeed: 14.2,
      weatherCode: 3,
      description: 'Пасмурно',
      kind: 'cloudy',
      isDay: false,
    },
    hourly: [
      ['2026-12-09T17:00', -3.4, 20, 3, 'Пасмурно', 'cloudy'],
      ['2026-12-09T18:00', -3.9, 35, 71, 'Небольшой снег', 'snow'],
      ['2026-12-09T19:00', -4.2, 60, 73, 'Снег', 'snow'],
      ['2026-12-09T20:00', -4.6, 40, 3, 'Пасмурно', 'cloudy'],
    ].map(
      ([
        time,
        temperature,
        precipitationProbability,
        weatherCode,
        description,
        kind,
      ]) => ({
        time,
        temperature,
        precipitationProbability,
        windSpeed: 12,
        weatherCode,
        description,
        kind,
      }),
    ),
    walkingAdviceCode: 'snow',
    walkingAdvice:
      'Возможен снег: выбирайте нескользкую обувь и тёплую одежду.',
    fetchedAtUtc: '2026-12-09T15:05:00Z',
    source: {
      name: 'Open-Meteo',
      url: 'https://open-meteo.com/',
      license: 'CC BY 4.0',
      licenseUrl: 'https://creativecommons.org/licenses/by/4.0/',
    },
    ...overrides,
  }
}

export function problemDetails(status, message, errors) {
  return {
    title: message,
    status,
    message,
    traceId: 'mock-trace-id',
    correlationId: 'mock-correlation-id',
    ...(errors && { errors }),
  }
}
