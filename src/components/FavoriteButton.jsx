import { useState } from 'react'
import { useTranslation } from 'react-i18next'

import { useFavoritesStore } from '../store/favoritesStore'
import Icon from './Icon'

function FavoriteButton({ routeId, title, className = '' }) {
  const { t } = useTranslation()
  const isFavorite = useFavoritesStore((state) =>
    state.routeIds.includes(Number(routeId)),
  )
  const toggle = useFavoritesStore((state) => state.toggle)
  const [announcement, setAnnouncement] = useState('')

  function handleClick() {
    toggle(routeId)
    setAnnouncement(
      t(isFavorite ? 'favorites.removed' : 'favorites.added', { title }),
    )
  }

  return (
    <span className={`favorite-control ${className}`.trim()}>
      <button
        type="button"
        className={`favorite-button${isFavorite ? ' is-active' : ''}`}
        aria-pressed={isFavorite}
        aria-label={t(isFavorite ? 'favorites.remove' : 'favorites.add', {
          title,
        })}
        onClick={handleClick}
      >
        <Icon name={isFavorite ? 'heart-filled' : 'heart'} />
      </button>

      <span className="visually-hidden" role="status" aria-live="polite">
        {announcement}
      </span>
    </span>
  )
}

export default FavoriteButton
