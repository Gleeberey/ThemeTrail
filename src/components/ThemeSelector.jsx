import { useTranslation } from 'react-i18next'

import Icon from './Icon'
import { pluralizePlaces } from '../utils/cityNames'

function ThemeSelector({ themes, selectedTheme, onSelectTheme }) {
  const { t } = useTranslation()

  return (
    <section id="themes" className="themes-section">
      <div className="section-heading">
        <div>
          <h2>{t('themes.title')}</h2>
          <p>{t('themes.subtitle')}</p>
        </div>

        <span className="section-number">{t('themes.number')}</span>
      </div>

      <div className="themes-grid">
        {themes.map((theme) => {
          const selected = selectedTheme?.id === theme.id

          return (
            <button
              key={theme.id}
              className={`theme-card ${selected ? 'selected' : ''}`}
              onClick={() => onSelectTheme(theme)}
              aria-pressed={selected}
            >
              <div className="theme-image">
                {theme.image ? (
                  <img src={theme.image} alt="" loading="lazy" />
                ) : (
                  <div className="place-image-placeholder" aria-hidden="true" />
                )}

                <span className="theme-icon">
                  <Icon name={theme.icon} />
                </span>
              </div>

              <div className="theme-content">
                <h3>{theme.title}</h3>
                <p>{theme.subtitle}</p>

                <span className="theme-status">
                  {selected ? (
                    <>
                      <Icon name="check" />
                      {t('themes.selected')}
                    </>
                  ) : theme.placeCount != null ? (
                    t('themes.cardMeta', {
                      places: pluralizePlaces(t, theme.placeCount),
                    })
                  ) : (
                    t('themes.walkingRoute')
                  )}
                </span>
              </div>

              {!selected && <Icon name="arrow" className="theme-arrow" />}
            </button>
          )
        })}
      </div>
    </section>
  )
}

export default ThemeSelector
