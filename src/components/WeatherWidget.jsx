import { useApiQuery } from '../hooks/useApiQuery'
import { getWeather } from '../services/routeService'
import Icon from './Icon'
import './WeatherWidget.css'

const formatTemperature = (value) =>
  `${Math.round(value) < 0 ? '−' : ''}${Math.abs(Math.round(value))}°`

// Open-Meteo returns local times of the city as "2026-12-09T17:00".
const localHour = (time) => time?.slice(11, 16) ?? ''

// A clear or partly cloudy sky after dark gets a moon instead of the sun.
const NIGHT_ICONS = {
  clear: 'clear-night',
  'partly-cloudy': 'partly-cloudy-night',
}

function weatherIconName(kind, isDay) {
  return isDay === false && NIGHT_ICONS[kind] ? NIGHT_ICONS[kind] : kind
}

function formatUpdatedAt(fetchedAtUtc, timezone) {
  try {
    return new Intl.DateTimeFormat('ru-RU', {
      hour: '2-digit',
      minute: '2-digit',
      timeZone: timezone,
    }).format(new Date(fetchedAtUtc))
  } catch {
    return null
  }
}

/**
 * Current weather and the next hours for a city. Shows nothing invented:
 * while loading a status line, on failure an unavailable notice with retry.
 */
function WeatherWidget({ cityId, cityName, hours = 6, compact = false }) {
  const query = useApiQuery(`weather:${cityId}`, (signal) =>
    getWeather(cityId, { signal }),
  )
  const title = cityName ? `Погода: ${cityName}` : 'Погода'

  if (query.isLoading) {
    return (
      <section className="weather-widget" aria-busy="true" aria-label={title}>
        <p className="weather-status" role="status">
          Загружаем погоду…
        </p>
      </section>
    )
  }

  if (query.error || !query.data) {
    return (
      <section className="weather-widget" aria-label={title}>
        <p className="weather-status" role="status">
          Погода сейчас недоступна. Маршруты и карта работают как обычно.
        </p>
        <button
          type="button"
          className="weather-retry"
          aria-label="Повторить загрузку погоды"
          onClick={query.reload}
        >
          Повторить
        </button>
      </section>
    )
  }

  const { current, hourly, walkingAdvice, fetchedAtUtc, timezone, source } =
    query.data
  const updatedAt = formatUpdatedAt(fetchedAtUtc, timezone)
  const nextHours = hourly.slice(0, hours)

  return (
    <section
      className={`weather-widget${compact ? ' weather-widget--compact' : ''}`}
      aria-label={title}
    >
      <div className="weather-current">
        <Icon
          name={weatherIconName(current.kind, current.isDay)}
          className="weather-icon"
        />
        <div>
          <p className="weather-temperature">
            {formatTemperature(current.temperature)}
            <span className="visually-hidden"> по Цельсию</span>
          </p>
          <p className="weather-description">{current.description}</p>
        </div>
        <dl className="weather-facts">
          <div>
            <dt>Ощущается</dt>
            <dd>{formatTemperature(current.apparentTemperature)}</dd>
          </div>
          {current.precipitationProbability !== null && (
            <div>
              <dt>Осадки</dt>
              <dd>{current.precipitationProbability}%</dd>
            </div>
          )}
          <div>
            <dt>Ветер</dt>
            <dd>{Math.round(current.windSpeed)} км/ч</dd>
          </div>
        </dl>
      </div>

      {nextHours.length > 0 && (
        <ol className="weather-hours" aria-label="Прогноз по часам">
          {nextHours.map((hour) => (
            <li key={hour.time}>
              <span className="weather-hour-time">{localHour(hour.time)}</span>
              <Icon
                name={weatherIconName(hour.kind, hour.isDay)}
                className="weather-hour-icon"
              />
              <span className="visually-hidden">{hour.description}, </span>
              <span>{formatTemperature(hour.temperature)}</span>
              {hour.precipitationProbability !== null && (
                <span className="weather-hour-rain">
                  {hour.precipitationProbability}%
                </span>
              )}
            </li>
          ))}
        </ol>
      )}

      {walkingAdvice && (
        <p className="weather-advice">
          {walkingAdvice}{' '}
          <span className="weather-disclaimer">
            Это подсказка по прогнозу, а не гарантия безопасности.
          </span>
        </p>
      )}

      <p className="weather-source">
        {updatedAt && <>Обновлено в {updatedAt} по местному времени · </>}
        <a href={source.url} target="_blank" rel="noopener noreferrer">
          Weather data by Open-Meteo.com
        </a>{' '}
        (
        <a href={source.licenseUrl} target="_blank" rel="noopener noreferrer">
          {source.license}
        </a>
        )
      </p>
    </section>
  )
}

export default WeatherWidget
