import { useEffect } from 'react'
import { useTranslation } from 'react-i18next'

import Icon from './Icon'
import { useRoutePreferencesStore } from '../store/routePreferencesStore'

function CitySelect() {
  const { t, i18n } = useTranslation()
  const cities = useRoutePreferencesStore((state) => state.cities)
  const cityId = useRoutePreferencesStore((state) => state.cityId)
  const status = useRoutePreferencesStore((state) => state.citiesStatus)
  const setCityId = useRoutePreferencesStore((state) => state.setCityId)
  const loadCities = useRoutePreferencesStore((state) => state.loadCities)

  // The header is always mounted: it reloads the city names for a new language.
  useEffect(() => {
    loadCities()
  }, [loadCities, i18n.language])

  if (status === 'error') {
    return (
      <button
        type="button"
        className="city-pill city-pill-retry"
        onClick={() => loadCities({ force: true })}
      >
        {t('city.loadFailed')}
      </button>
    )
  }

  return (
    <span className="city-pill">
      <Icon name="pin" />

      <label htmlFor="citySelect" className="visually-hidden">
        {t('city.label')}
      </label>

      <select
        id="citySelect"
        className="city-select"
        value={cityId ?? ''}
        disabled={cities.length === 0}
        onChange={(event) => setCityId(Number(event.target.value))}
      >
        {cities.length === 0 && <option value="">{t('city.loading')}</option>}

        {cities.map((city) => (
          <option key={city.id} value={city.id}>
            {city.displayName ?? city.name}
          </option>
        ))}
      </select>
    </span>
  )
}

export default CitySelect
