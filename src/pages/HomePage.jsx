import { useEffect, useMemo } from 'react'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router-dom'

import DescriptionText from '../components/DescriptionText'
import Header from '../components/Header'
import Footer from '../components/Footer'
import RoutePlannerForm from '../components/RoutePlannerForm'
import ThemeSelector from '../components/ThemeSelector'
import WeatherWidget from '../components/WeatherWidget'
import PlaceCard from '../components/PlaceCard'
import ImageAttribution from '../components/ImageAttribution'
import GeolocationMessage from '../components/GeolocationMessage'
import ErrorState from '../components/ErrorState'
import LoadingState from '../components/LoadingState'
import Icon from '../components/Icon'
import { useFormatters } from '../hooks/useFormatters'
import { useGeolocation } from '../hooks/useGeolocation'
import { useApiQuery } from '../hooks/useApiQuery'
import { getRoutes } from '../services/routeService'
import { useRoutePreferencesStore } from '../store/routePreferencesStore'
import { getLocalizedCityForms, pluralizePlaces } from '../utils/cityNames'
import { FAR_CITY_METERS, nearestCity } from '../utils/geo'
import { getRouteStats, orderPlaces } from '../utils/routeMap'
import '../App.css'

/** Theme card model built from a route of the selected city. */
function toThemeCard(route) {
  return {
    id: route.themeSlug,
    title: route.title,
    subtitle: route.subtitle,
    image: route.imageUrl,
    icon: route.icon,
    placeCount: route.places.length,
  }
}

function HomeHero({ city, heroRoute }) {
  const { t, i18n } = useTranslation()
  const names = getLocalizedCityForms(
    city,
    i18n.resolvedLanguage ?? i18n.language,
  )
  // The city's own photo when the catalog has one, otherwise the cover of its history route.
  const hero = city?.imageUrl
    ? {
        url: city.imageUrl,
        attribution: city.imageAttribution,
        alt: names?.nominative ?? '',
      }
    : heroRoute?.imageUrl
      ? {
          url: heroRoute.imageUrl,
          attribution: heroRoute.imageAttribution,
          alt: names
            ? t('home.heroAlt', {
                city: names.nominative,
                title: heroRoute.title,
              })
            : '',
        }
      : null

  return (
    <section className="hero">
      <div className="hero-content">
        <span className="eyebrow">
          <i />
          {t('home.eyebrow')}
        </span>

        <h1>
          {names
            ? t('home.heroTitle', { city: names.accusative })
            : t('home.heroTitleNoCity')}
          <br />
          {t('home.heroTitleSuffix')}
        </h1>

        <p>
          {names
            ? t('home.heroText', { city: names.instrumental })
            : t('home.heroTextNoCity')}
        </p>

        {city?.description && (
          <DescriptionText
            item={city}
            text={city.description}
            className="hero-city-description"
          />
        )}

        <a href="#themes" className="hero-button">
          {t('home.findRoute')}
          <Icon name="arrow" />
        </a>
      </div>

      <div className="hero-image">
        {hero ? (
          <img src={hero.url} alt={hero.alt} />
        ) : (
          <div className="place-image-placeholder" aria-hidden="true">
            <Icon name="pin" />
          </div>
        )}

        {hero && (
          <ImageAttribution
            attribution={hero.attribution}
            className="hero-attribution"
          />
        )}

        {names && (
          <div className="hero-badge">
            <Icon name="pin" />
            {t('home.badge', { city: names.nominative })}
          </div>
        )}
      </div>
    </section>
  )
}

/** Locates the user on request and selects the nearest catalogue city. */
function NearestCityAction() {
  const { t, language, distance: formatDistance } = useFormatters()
  const cities = useRoutePreferencesStore((state) => state.cities)
  const setCityId = useRoutePreferencesStore((state) => state.setCityId)
  const geo = useGeolocation()
  const nearest = useMemo(
    () => nearestCity(geo.position, cities),
    [geo.position, cities],
  )
  const nearestId = nearest?.city.id

  // A new fix (new position object) selects the city again, even the same one.
  useEffect(() => {
    if (nearestId != null) setCityId(nearestId)
  }, [geo.position, nearestId, setCityId])

  const cityName = nearest
    ? (getLocalizedCityForms(nearest.city, language)?.nominative ??
      nearest.city.name)
    : ''

  return (
    <div className="locate-section">
      <div className="locate-controls">
        <button
          type="button"
          className="locate-button"
          onClick={geo.locate}
          disabled={geo.status === 'locating'}
        >
          {t('geo.nearestCity')}
        </button>
        <span className="route-map-note locate-privacy">
          {t('geo.privacy')}
        </span>
      </div>
      <GeolocationMessage status={geo.status} />
      {geo.status === 'located' && (
        <p className="route-map-note" role="status">
          {nearest
            ? nearest.distance > FAR_CITY_METERS
              ? t('geo.nearestCityFar', {
                  city: cityName,
                  distance: formatDistance(nearest.distance),
                })
              : t('geo.nearestCityResult', { city: cityName })
            : t('geo.unavailable')}
        </p>
      )}
    </div>
  )
}

function SelectedRoute({ route }) {
  const {
    t,
    distance: formatDistance,
    duration: formatDuration,
  } = useFormatters()
  const places = useMemo(() => orderPlaces(route.places), [route])
  const { distanceMeters, durationMinutes } = getRouteStats(route, null)
  const distance = formatDistance(distanceMeters)
  const duration = formatDuration(durationMinutes)

  return (
    <>
      <div className="route-header">
        <div>
          <span className="route-label">{t('home.yourRoute')}</span>

          <h2>{route.title}</h2>

          <DescriptionText item={route} text={route.description} />
        </div>

        <span className="walking-pill">
          <Icon name="walk" />
          {t('travelMode.walking')}
          <span>·</span>
          {pluralizePlaces(t, places.length)}
          {distance && (
            <>
              <span>·</span>
              {distance}
            </>
          )}
          {duration && (
            <>
              <span>·</span>
              {duration}
            </>
          )}
        </span>
      </div>

      {places.length > 0 ? (
        <ol className="places-grid">
          {places.map((place, index) => (
            <PlaceCard key={place.id} place={place} index={index} />
          ))}
        </ol>
      ) : (
        <div className="empty-state">{t('route.noPlaces')}</div>
      )}

      <div className="route-open-link">
        <Link to={`/routes/${route.id}`} className="hero-button">
          {t('home.openOnMap')}
          <Icon name="arrow" />
        </Link>

        <p className="route-hint">
          <Icon name="walk" />
          {t('home.hint')}
        </p>
      </div>
    </>
  )
}

function HomePage() {
  const { t, i18n } = useTranslation()
  const language = i18n.resolvedLanguage ?? i18n.language
  const cityId = useRoutePreferencesStore((state) => state.cityId)
  const cities = useRoutePreferencesStore((state) => state.cities)
  const citiesStatus = useRoutePreferencesStore((state) => state.citiesStatus)
  const loadCities = useRoutePreferencesStore((state) => state.loadCities)
  const selectedThemeSlug = useRoutePreferencesStore(
    (state) => state.selectedThemeSlug,
  )
  const setSelectedThemeSlug = useRoutePreferencesStore(
    (state) => state.setSelectedThemeSlug,
  )

  useEffect(() => {
    loadCities()
  }, [loadCities])

  const city = cities.find((item) => item.id === cityId)

  // Routes of the city chosen in the header; refetched when the city changes.
  const routesQuery = useApiQuery(`home-routes:${cityId}`, (signal) =>
    cityId === null
      ? Promise.resolve(null)
      : getRoutes({ cityId, sort: 'id' }, { signal }),
  )
  const routes = routesQuery.data ?? []

  // The selected theme survives a city change; a city without that theme
  // falls back to its first route.
  const selectedRoute =
    routes.find((route) => route.themeSlug === selectedThemeSlug) ?? routes[0]
  const heroRoute =
    routes.find((route) => route.themeSlug === 'history') ?? routes[0]

  const citiesFailed = citiesStatus === 'error'
  const isLoading =
    !citiesFailed &&
    (cityId === null ? citiesStatus !== 'loaded' : routesQuery.isLoading)
  const showContent = !isLoading && !citiesFailed && !routesQuery.error

  return (
    <div className="app">
      <Header />

      <main className="container" id="main" tabIndex={-1}>
        <HomeHero city={city} heroRoute={showContent ? heroRoute : null} />

        <NearestCityAction />

        {city && (
          <WeatherWidget
            key={city.id}
            cityId={city.id}
            cityName={getLocalizedCityForms(city, language)?.nominative}
          />
        )}

        {citiesFailed && (
          <ErrorState
            error={{ status: 0 }}
            onRetry={() => loadCities({ force: true })}
          />
        )}

        {isLoading && <LoadingState>{t('home.loading')}</LoadingState>}

        {!isLoading && routesQuery.error && (
          <ErrorState error={routesQuery.error} onRetry={routesQuery.reload} />
        )}

        {showContent &&
          (routes.length > 0 ? (
            <ThemeSelector
              themes={routes.map(toThemeCard)}
              selectedTheme={{ id: selectedRoute.themeSlug }}
              onSelectTheme={(theme) => setSelectedThemeSlug(theme.id)}
            />
          ) : (
            <div className="empty-state" role="status">
              {t('home.noRoutes')}
            </div>
          ))}

        <RoutePlannerForm />

        {showContent && selectedRoute && (
          <section className="route-section" aria-live="polite">
            <SelectedRoute route={selectedRoute} />
          </section>
        )}
      </main>

      <Footer />
    </div>
  )
}

export default HomePage
