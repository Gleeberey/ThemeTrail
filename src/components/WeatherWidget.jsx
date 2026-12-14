import { useTranslation } from 'react-i18next'

import { useApiQuery } from '../hooks/useApiQuery'
import { getWeather } from '../services/routeService'
import Icon from './Icon'
import './WeatherWidget.css'

const formatTemperature = (value) =>
  `${Math.round(value) < 0 ? '−' : ''}${Math.abs(Math.round(value))}°`

// Open-Meteo returns local times of the city as "2026-12-09T17:00". The
// wall-clock time is formatted as if it were UTC so that no zone shifts it.
function localHour(time, language) {
  try {
    return new Intl.DateTimeFormat(language, {
      hour: '2-digit',
      minute: '2-digit',
      timeZone: 'UTC',
    }).format(new Date(`${time}:00Z`))
  } catch {
    return time?.slice(11, 16) ?? ''
  }
}

// A clear or partly cloudy sky after dark gets a moon instead of the sun.
const NIGHT_ICONS = {
  clear: 'clear-night',
  'partly-cloudy': 'partly-cloudy-night',
}

function weatherIconName(kind, isDay) {
  return isDay === false && NIGHT_ICONS[kind] ? NIGHT_ICONS[kind] : kind
}

function formatUpdatedAt(fetchedAtUtc, timezone, language) {
  try {
    return new Intl.DateTimeFormat(language, {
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
  const { t, i18n } = useTranslation()
  const language = i18n.resolvedLanguage ?? i18n.language
  const query = useApiQuery(`weather:${cityId}`, (signal) =>
    getWeather(cityId, { signal }),
  )
  const title = cityName
    ? t('weather.titleCity', { city: cityName })
    : t('weather.title')

  // The API texts are Russian; known codes are shown in the interface language.
  const describe = (entry) =>
    t(`weather.codes.${entry.weatherCode}`, { defaultValue: entry.description })

  if (query.isLoading) {
    return (
      <section className="weather-widget" aria-busy="true" aria-label={title}>
        <p className="weather-status" role="status">
          {t('weather.loading')}
        </p>
      </section>
    )
  }

  if (query.error || !query.data) {
    return (
      <section className="weather-widget" aria-label={title}>
        <p className="weather-status" role="status">
          {t('weather.unavailable')}
        </p>
        <button
          type="button"
          className="weather-retry"
          aria-label={t('weather.retryLabel')}
          onClick={query.reload}
        >
          {t('common.retry')}
        </button>
      </section>
    )
  }

  const {
    current,
    hourly,
    walkingAdvice,
    walkingAdviceCode,
    fetchedAtUtc,
    timezone,
    source,
  } = query.data
  const updatedAt = formatUpdatedAt(fetchedAtUtc, timezone, language)
  const advice = walkingAdvice
    ? t(`weather.advice.${walkingAdviceCode}`, { defaultValue: walkingAdvice })
    : null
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
            <span className="visually-hidden"> {t('weather.celsius')}</span>
          </p>
          <p className="weather-description">{describe(current)}</p>
        </div>
        <dl className="weather-facts">
          <div>
            <dt>{t('weather.feelsLike')}</dt>
            <dd>{formatTemperature(current.apparentTemperature)}</dd>
          </div>
          {current.precipitationProbability !== null && (
            <div>
              <dt>{t('weather.precipitation')}</dt>
              <dd>
                {t('common.percent', {
                  value: current.precipitationProbability,
                })}
              </dd>
            </div>
          )}
          <div>
            <dt>{t('weather.wind')}</dt>
            <dd>
              {t('weather.windValue', {
                value: Math.round(current.windSpeed),
              })}
            </dd>
          </div>
        </dl>
      </div>

      {nextHours.length > 0 && (
        <ol className="weather-hours" aria-label={t('weather.hourly')}>
          {nextHours.map((hour) => (
            <li key={hour.time}>
              <span className="weather-hour-time">
                {localHour(hour.time, language)}
              </span>
              <Icon
                name={weatherIconName(hour.kind, hour.isDay)}
                className="weather-hour-icon"
              />
              <span className="visually-hidden">{describe(hour)}, </span>
              <span>{formatTemperature(hour.temperature)}</span>
              {hour.precipitationProbability !== null && (
                <span className="weather-hour-rain">
                  {t('common.percent', {
                    value: hour.precipitationProbability,
                  })}
                </span>
              )}
            </li>
          ))}
        </ol>
      )}

      {advice && (
        <p className="weather-advice">
          {advice}{' '}
          <span className="weather-disclaimer">{t('weather.disclaimer')}</span>
        </p>
      )}

      <p className="weather-source">
        {updatedAt && <>{t('weather.updatedAt', { time: updatedAt })} · </>}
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
