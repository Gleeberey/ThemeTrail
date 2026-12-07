function RouteFilters({
  searchQuery,
  onSearchChange,
  sortOrder,
  onSortChange,
  themes = [],
  themeId = '',
  onThemeChange,
}) {
  return (
    <div className="route-filters" role="search">
      <div className="route-filter-field">
        <label htmlFor="routeSearch">Поиск маршрута</label>

        <input
          id="routeSearch"
          type="search"
          value={searchQuery}
          placeholder="Например, собор"
          onChange={(event) => onSearchChange(event.target.value)}
        />
      </div>

      {onThemeChange && (
        <div className="route-filter-field">
          <label htmlFor="routeTheme">Тема</label>

          <select
            id="routeTheme"
            value={themeId}
            onChange={(event) => onThemeChange(event.target.value)}
          >
            <option value="">Все темы</option>

            {themes.map((theme) => (
              <option key={theme.id} value={theme.id}>
                {theme.name}
              </option>
            ))}
          </select>
        </div>
      )}

      <div className="route-filter-field">
        <label htmlFor="routeSort">Сортировка</label>

        <select
          id="routeSort"
          value={sortOrder}
          onChange={(event) => onSortChange(event.target.value)}
        >
          <option value="id">По умолчанию</option>
          <option value="title">Название A–Z</option>
          <option value="title-desc">Название Z–A</option>
        </select>
      </div>
    </div>
  )
}

export default RouteFilters
