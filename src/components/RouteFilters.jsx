import { useRef } from 'react'
import { useTranslation } from 'react-i18next'

import { DISTANCE_RANGES, DURATION_RANGES } from '../utils/routeFilters'

function RouteFilters({
  searchQuery,
  onSearchChange,
  sortOrder,
  onSortChange,
  themes = [],
  themeId = '',
  onThemeChange,
  onlyFavorites,
  onFavoritesChange,
  distance = '',
  onDistanceChange,
  duration = '',
  onDurationChange,
  onReset,
}) {
  const { t } = useTranslation()
  const searchRef = useRef(null)

  return (
    <div className="route-filters" role="search">
      <div className="route-filter-field">
        <label htmlFor="routeSearch">{t('routes.search')}</label>

        <input
          id="routeSearch"
          ref={searchRef}
          type="search"
          value={searchQuery}
          placeholder={t('routes.searchPlaceholder')}
          onChange={(event) => onSearchChange(event.target.value)}
        />
      </div>

      {onThemeChange && (
        <div className="route-filter-field">
          <label htmlFor="routeTheme">{t('routes.theme')}</label>

          <select
            id="routeTheme"
            value={themeId}
            onChange={(event) => onThemeChange(event.target.value)}
          >
            <option value="">{t('routes.allThemes')}</option>

            {themes.map((theme) => (
              <option key={theme.id} value={theme.id}>
                {theme.name}
              </option>
            ))}
          </select>
        </div>
      )}

      {onDistanceChange && (
        <div className="route-filter-field">
          <label htmlFor="routeDistance">{t('routes.distance')}</label>

          <select
            id="routeDistance"
            value={distance}
            onChange={(event) => onDistanceChange(event.target.value)}
          >
            <option value="">{t('routes.anyDistance')}</option>

            {DISTANCE_RANGES.map((range) => (
              <option key={range.value} value={range.value}>
                {t(range.labelKey)}
              </option>
            ))}
          </select>
        </div>
      )}

      {onDurationChange && (
        <div className="route-filter-field">
          <label htmlFor="routeDuration">{t('routes.duration')}</label>

          <select
            id="routeDuration"
            value={duration}
            onChange={(event) => onDurationChange(event.target.value)}
          >
            <option value="">{t('routes.anyDuration')}</option>

            {DURATION_RANGES.map((range) => (
              <option key={range.value} value={range.value}>
                {t(range.labelKey)}
              </option>
            ))}
          </select>
        </div>
      )}

      <div className="route-filter-field">
        <label htmlFor="routeSort">{t('routes.sort')}</label>

        <select
          id="routeSort"
          value={sortOrder}
          onChange={(event) => onSortChange(event.target.value)}
        >
          <option value="id">{t('routes.sortDefault')}</option>
          <option value="title">{t('routes.sortTitleAsc')}</option>
          <option value="title-desc">{t('routes.sortTitleDesc')}</option>
        </select>
      </div>

      {onFavoritesChange && (
        <label className="route-filter-check">
          <input
            type="checkbox"
            checked={Boolean(onlyFavorites)}
            onChange={(event) => onFavoritesChange(event.target.checked)}
          />

          {t('routes.onlyFavorites')}
        </label>
      )}

      {onReset && (
        <button
          type="button"
          className="route-filters-reset"
          onClick={() => {
            onReset()
            searchRef.current?.focus()
          }}
        >
          {t('routes.reset')}
        </button>
      )}
    </div>
  )
}

export default RouteFilters
