import { useTranslation } from 'react-i18next'
import { Link } from 'react-router-dom'

import { pluralizePlaces } from '../utils/cityNames'
import DescriptionText from './DescriptionText'

/** Catalogue card; `action` (a button) sits beside the link, never inside it. */
function RouteCard({ route, action }) {
  const { t } = useTranslation()

  return (
    <li className="route-list-item">
      <Link to={`/routes/${route.id}`} className="theme-card">
        <div className="theme-content">
          <h2 className="route-card-title">{route.title}</h2>

          <DescriptionText item={route} text={route.description} />

          <div className="theme-status">
            {pluralizePlaces(t, route.places.length)}
            {route.durationMinutes
              ? ` · ${t('units.minutes', { value: route.durationMinutes })}`
              : ''}
          </div>
        </div>
      </Link>

      {action}
    </li>
  )
}

export default RouteCard
