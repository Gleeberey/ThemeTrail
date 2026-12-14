import { useTranslation } from 'react-i18next'

function RouteFilters({
  searchQuery,
  onSearchChange,
  sortOrder,
  onSortChange,
  themes = [],
  themeId = '',
  onThemeChange,
}) {
  const { t } = useTranslation()

  return (
    <div className="route-filters" role="search">
      <div className="route-filter-field">
        <label htmlFor="routeSearch">{t('routes.search')}</label>

        <input
          id="routeSearch"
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
    </div>
  )
}

export default RouteFilters
