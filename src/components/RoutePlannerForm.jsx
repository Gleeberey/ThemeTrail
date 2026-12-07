import { useEffect, useRef, useState } from 'react'
import { Link } from 'react-router-dom'

import ErrorState from './ErrorState'
import LoadingState from './LoadingState'
import { useApiQuery } from '../hooks/useApiQuery'
import { isAbortError } from '../services/apiClient'
import { getRecommendations, getThemes } from '../services/routeService'
import { useRoutePreferencesStore } from '../store/routePreferencesStore'
import { getCityNameForms, pluralizePlaces } from '../utils/cityNames'

function RoutePlannerForm() {
  const duration = useRoutePreferencesStore((state) => state.duration)
  const startPoint = useRoutePreferencesStore((state) => state.startPoint)
  const cityId = useRoutePreferencesStore((state) => state.cityId)
  const selectedThemeSlug = useRoutePreferencesStore(
    (state) => state.selectedThemeSlug,
  )
  const setDuration = useRoutePreferencesStore((state) => state.setDuration)
  const setStartPoint = useRoutePreferencesStore((state) => state.setStartPoint)
  const loadCities = useRoutePreferencesStore((state) => state.loadCities)

  const [errors, setErrors] = useState({})
  const [isSubmitted, setIsSubmitted] = useState(false)
  // Slugs of additional themes the user ticked besides the selected one.
  const [extraSlugs, setExtraSlugs] = useState([])
  // idle | loading | success | error
  const [status, setStatus] = useState('idle')
  const [recommendations, setRecommendations] = useState([])
  const [requestError, setRequestError] = useState(null)
  const controllerRef = useRef(null)

  const themesQuery = useApiQuery('planner-themes', (signal) =>
    getThemes({ signal }),
  )
  const apiThemes = themesQuery.data ?? []
  const citiesStatus = useRoutePreferencesStore((state) => state.citiesStatus)
  // The theme chosen on the home page leads the recommendation request.
  const primarySlug = selectedThemeSlug

  // Wait for the reference data, unless loading it already failed.
  const isPreparing =
    themesQuery.isLoading ||
    (cityId === null && citiesStatus !== 'error' && citiesStatus !== 'loaded')

  useEffect(() => {
    loadCities()
  }, [loadCities])

  // Abort a pending request when the form unmounts.
  useEffect(() => () => controllerRef.current?.abort(), [])

  function resetResult() {
    setIsSubmitted(false)
    setStatus('idle')
  }

  async function requestRecommendations() {
    const primary = apiThemes.find((theme) => theme.slug === primarySlug)
    const preferredThemeIds = [
      ...(primary ? [primary.id] : []),
      ...apiThemes
        .filter(
          (theme) =>
            theme.slug !== primarySlug && extraSlugs.includes(theme.slug),
        )
        .map((theme) => theme.id),
    ]

    controllerRef.current?.abort()

    if (cityId === null || !primary) {
      // Cities or themes failed to load, so there is nothing to ask about.
      setRequestError({ status: 0 })
      setStatus('error')
      return
    }

    const controller = new AbortController()
    controllerRef.current = controller

    setStatus('loading')
    setRequestError(null)

    try {
      const result = await getRecommendations(
        { cityId, preferredThemeIds },
        { signal: controller.signal },
      )

      setRecommendations(result)
      setStatus('success')
    } catch (error) {
      if (isAbortError(error) || controller.signal.aborted) {
        return
      }

      setRequestError(error)
      setStatus('error')
    }
  }

  function handleSubmit(event) {
    event.preventDefault()

    const newErrors = {}

    if (!startPoint.trim()) {
      newErrors.startPoint = 'Укажите стартовую точку маршрута.'
    } else if (startPoint.trim().length < 3) {
      newErrors.startPoint = 'Введите более точное название места.'
    }

    if (duration < 60 || duration > 180) {
      newErrors.duration = 'Продолжительность должна быть от 60 до 180 минут.'
    }

    setErrors(newErrors)

    if (Object.keys(newErrors).length === 0) {
      setIsSubmitted(true)
      requestRecommendations()
    } else {
      setIsSubmitted(false)
    }
  }

  function toggleExtraTheme(slug) {
    setExtraSlugs((current) =>
      current.includes(slug)
        ? current.filter((item) => item !== slug)
        : [...current, slug],
    )
    resetResult()
  }

  return (
    <section className="planner-section">
      <div className="section-heading">
        <div>
          <h2>Настройте прогулку</h2>
          <p>Укажите стартовую точку и желаемую продолжительность маршрута.</p>
        </div>

        <span className="section-number">02 — Параметры</span>
      </div>

      <form className="planner-form" onSubmit={handleSubmit}>
        <div className="planner-field">
          <label htmlFor="startPoint">Стартовая точка</label>

          <input
            id="startPoint"
            type="text"
            value={startPoint}
            placeholder="Например, главная площадь"
            onChange={(event) => {
              setStartPoint(event.target.value)
              resetResult()
            }}
          />

          {errors.startPoint && (
            <span className="form-error">{errors.startPoint}</span>
          )}
        </div>

        <div className="planner-field">
          <label htmlFor="duration">Продолжительность</label>

          <select
            id="duration"
            value={duration}
            onChange={(event) => {
              setDuration(Number(event.target.value))
              resetResult()
            }}
          >
            <option value={60}>1 час</option>
            <option value={90}>1,5 часа</option>
            <option value={120}>2 часа</option>
            <option value={150}>2,5 часа</option>
            <option value={180}>3 часа</option>
          </select>

          {errors.duration && (
            <span className="form-error">{errors.duration}</span>
          )}
        </div>

        {apiThemes.length > 1 && (
          <fieldset className="planner-field planner-themes">
            <legend>Дополнительные темы</legend>

            {apiThemes
              .filter((theme) => theme.slug !== primarySlug)
              .map((theme) => (
                <label key={theme.id} className="planner-checkbox">
                  <input
                    type="checkbox"
                    checked={extraSlugs.includes(theme.slug)}
                    onChange={() => toggleExtraTheme(theme.slug)}
                  />
                  {theme.name}
                </label>
              ))}
          </fieldset>
        )}

        <button
          type="submit"
          className="hero-button"
          disabled={status === 'loading' || isPreparing}
        >
          Применить параметры
        </button>
      </form>

      {isSubmitted && (
        <div className="form-success" aria-live="polite">
          Параметры сохранены. Маршрут будет рассчитан от точки «{startPoint}»
          примерно на {duration} минут.
        </div>
      )}

      {status === 'loading' && (
        <LoadingState>Подбираем маршруты...</LoadingState>
      )}

      {status === 'error' && requestError && (
        <ErrorState error={requestError} onRetry={requestRecommendations} />
      )}

      {status === 'success' && recommendations.length === 0 && (
        <div className="empty-state" role="status">
          Подходящих маршрутов не найдено. Попробуйте выбрать другие темы.
        </div>
      )}

      {status === 'success' && recommendations.length > 0 && (
        <div className="planner-results">
          <h3>Рекомендуемые маршруты</h3>

          <ol aria-label="Рекомендации">
            {recommendations.map(({ preferenceRank, route }) => (
              <li key={route.id}>
                <Link to={`/routes/${route.id}`}>
                  {preferenceRank}. {route.title}
                </Link>
                <span>
                  {' '}
                  — {getCityNameForms(route.cityName)?.nominative},{' '}
                  {pluralizePlaces(route.places.length)}
                </span>
              </li>
            ))}
          </ol>
        </div>
      )}
    </section>
  )
}

export default RoutePlannerForm
