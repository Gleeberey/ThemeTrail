import { useEffect } from 'react'

import Icon from './Icon'
import { useRoutePreferencesStore } from '../store/routePreferencesStore'

function CitySelect() {
  const cities = useRoutePreferencesStore((state) => state.cities)
  const cityId = useRoutePreferencesStore((state) => state.cityId)
  const status = useRoutePreferencesStore((state) => state.citiesStatus)
  const setCityId = useRoutePreferencesStore((state) => state.setCityId)
  const loadCities = useRoutePreferencesStore((state) => state.loadCities)

  useEffect(() => {
    loadCities()
  }, [loadCities])

  if (status === 'error') {
    return (
      <button
        type="button"
        className="city-pill city-pill-retry"
        onClick={() => loadCities({ force: true })}
      >
        Не удалось загрузить города. Повторить
      </button>
    )
  }

  return (
    <span className="city-pill">
      <Icon name="pin" />

      <label htmlFor="citySelect" className="visually-hidden">
        Город
      </label>

      <select
        id="citySelect"
        className="city-select"
        value={cityId ?? ''}
        disabled={cities.length === 0}
        onChange={(event) => setCityId(Number(event.target.value))}
      >
        {cities.length === 0 && <option value="">Загрузка...</option>}

        {cities.map((city) => (
          <option key={city.id} value={city.id}>
            {city.name}
          </option>
        ))}
      </select>
    </span>
  )
}

export default CitySelect
