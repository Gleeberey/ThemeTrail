import { useEffect, useRef, useState } from 'react'
import { useTranslation } from 'react-i18next'

import DescriptionText from './DescriptionText'
import Icon from './Icon'
import ImageAttribution from './ImageAttribution'

function PlaceImage({ place, className, lazy = false }) {
  const { t } = useTranslation()

  if (!place.imageUrl) {
    return (
      <div
        className={`${className} place-image-placeholder`}
        role="img"
        aria-label={place.imageAlt || t('common.noImage', { name: place.name })}
      >
        <Icon name="pin" />
      </div>
    )
  }

  return (
    <img
      className={className}
      src={place.imageUrl}
      alt={place.imageAlt || place.name}
      loading={lazy ? 'lazy' : undefined}
    />
  )
}

function PlaceCard({ place, index }) {
  const { t } = useTranslation()
  const [isOpen, setIsOpen] = useState(false)
  const closeButtonRef = useRef(null)
  const openButtonRef = useRef(null)

  useEffect(() => {
    if (!isOpen) return

    const handleEscape = (event) => {
      if (event.key === 'Escape') {
        setIsOpen(false)
      }
    }

    document.addEventListener('keydown', handleEscape)
    document.body.style.overflow = 'hidden'
    closeButtonRef.current?.focus()

    const opener = openButtonRef.current

    return () => {
      document.removeEventListener('keydown', handleEscape)
      document.body.style.overflow = ''
      opener?.focus()
    }
  }, [isOpen])

  return (
    <>
      <li className="route-place">
        <div className="route-step">
          <span className="route-number">
            {String(index + 1).padStart(2, '0')}
          </span>

          <div className="route-line" />

          <Icon name="arrow" />
        </div>

        {/* The whole card opens the dialog on click; keyboard and screen
            readers use the real button in the heading. */}
        <article
          className="place-card place-card-clickable"
          onClick={() => setIsOpen(true)}
        >
          <PlaceImage place={place} className="place-image" lazy />

          <div className="place-content">
            <h3>
              <button
                ref={openButtonRef}
                type="button"
                className="place-card-open"
                aria-haspopup="dialog"
              >
                {place.name}
              </button>
            </h3>

            <DescriptionText item={place} text={place.description} />

            <div className="place-address">
              <Icon name="pin" />
              {place.address}
            </div>
          </div>
        </article>

        {/* Outside the clickable card: links must not nest in a button. */}
        <ImageAttribution attribution={place.imageAttribution} />
      </li>

      {isOpen && (
        <div className="place-modal-backdrop" onClick={() => setIsOpen(false)}>
          <div
            className="place-modal"
            role="dialog"
            aria-modal="true"
            aria-label={place.name}
            onClick={(event) => event.stopPropagation()}
          >
            <button
              ref={closeButtonRef}
              type="button"
              className="place-modal-close"
              onClick={() => setIsOpen(false)}
              aria-label={t('common.close')}
            >
              ×
            </button>

            <PlaceImage place={place} className="place-modal-image" />

            <div className="place-modal-content">
              <span className="place-modal-number">
                {String(index + 1).padStart(2, '0')}
              </span>

              <h2>{place.name}</h2>

              <DescriptionText item={place} text={place.description} />

              <div className="place-modal-address">
                <Icon name="pin" />
                {place.address}
              </div>

              <ImageAttribution attribution={place.imageAttribution} />
            </div>
          </div>
        </div>
      )}
    </>
  )
}

export default PlaceCard
