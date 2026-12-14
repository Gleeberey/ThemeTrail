import { useEffect, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'
import { Link } from 'react-router-dom'

import ErrorState from './ErrorState'
import LoadingState from './LoadingState'
import { useApiQuery } from '../hooks/useApiQuery'
import { isAbortError } from '../services/apiClient'
import { getRecommendations, getThemes } from '../services/routeService'
import { useRoutePreferencesStore } from '../store/routePreferencesStore'
import { getLocalizedCityForms, pluralizePlaces } from '../utils/cityNames'

function RoutePlannerForm() {
  const { t, i18n } = useTranslation()
  const language = i18n.resolvedLanguage ?? i18n.language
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
      newErrors.startPoint = t('planner.startPointRequired')
    } else if (startPoint.trim().length < 3) {
      newErrors.startPoint = t('planner.startPointShort')
    }

    if (duration < 60 || duration > 180) {
      newErrors.duration = t('planner.durationRange')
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
          <h2>{t('planner.title')}</h2>
          <p>{t('planner.subtitle')}</p>
        </div>

        <span className="section-number">{t('planner.number')}</span>
      </div>

      <form className="planner-form" onSubmit={handleSubmit}>
        <div className="planner-field">
          <label htmlFor="startPoint">{t('planner.startPoint')}</label>

          <input
            id="startPoint"
            type="text"
            value={startPoint}
            placeholder={t('planner.startPointPlaceholder')}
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
          <label htmlFor="duration">{t('planner.duration')}</label>

          <select
            id="duration"
            value={duration}
            onChange={(event) => {
              setDuration(Number(event.target.value))
              resetResult()
            }}
          >
            <option value={60}>{t('planner.durations.60')}</option>
            <option value={90}>{t('planner.durations.90')}</option>
            <option value={120}>{t('planner.durations.120')}</option>
            <option value={150}>{t('planner.durations.150')}</option>
            <option value={180}>{t('planner.durations.180')}</option>
          </select>

          {errors.duration && (
            <span className="form-error">{errors.duration}</span>
          )}
        </div>

        {apiThemes.length > 1 && (
          <fieldset className="planner-field planner-themes">
            <legend>{t('planner.extraThemes')}</legend>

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
          {t('planner.apply')}
        </button>
      </form>

      {isSubmitted && (
        <div className="form-success" aria-live="polite">
          {t('planner.saved', { startPoint, duration })}
        </div>
      )}

      {status === 'loading' && (
        <LoadingState>{t('planner.loading')}</LoadingState>
      )}

      {status === 'error' && requestError && (
        <ErrorState error={requestError} onRetry={requestRecommendations} />
      )}

      {status === 'success' && recommendations.length === 0 && (
        <div className="empty-state" role="status">
          {t('planner.empty')}
        </div>
      )}

      {status === 'success' && recommendations.length > 0 && (
        <div className="planner-results">
          <h3>{t('planner.results')}</h3>

          <ol aria-label={t('planner.resultsLabel')}>
            {recommendations.map(({ preferenceRank, route }) => (
              <li key={route.id}>
                <Link to={`/routes/${route.id}`}>
                  {preferenceRank}. {route.title}
                </Link>
                <span>
                  {' '}
                  {t('planner.resultMeta', {
                    city:
                      getLocalizedCityForms({ name: route.cityName }, language)
                        ?.nominative ?? route.cityName,
                    places: pluralizePlaces(t, route.places.length),
                  })}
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
