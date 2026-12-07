import { themes as prototypeThemes } from '../data/places'

/**
 * Fixtures shaped like the real ASP.NET Core API responses. They are built
 * from the prototype content so that mocks and the seeded database agree.
 */

export const cities = [{ id: 1, name: 'Vilnius', countryCode: 'LT' }]

export const themes = prototypeThemes.map((theme, index) => ({
  id: index + 1,
  slug: theme.id,
  name: theme.title,
  description: theme.subtitle,
  icon: theme.icon,
}))

let nextPlaceId = 1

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
  places: theme.places.map((place, placeIndex) => ({
    id: nextPlaceId++,
    name: place.name,
    description: place.description,
    address: place.address,
    imageUrl: place.image,
    imageAlt: place.alt,
    latitude: null,
    longitude: null,
    visitOrder: placeIndex + 1,
  })),
}))

/** Builds an RFC 9457 problem details body like the real API does. */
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
