import { useTranslation } from 'react-i18next'
import { Link } from 'react-router-dom'

import CitySelect from './CitySelect'
import Icon from './Icon'
import LanguageSwitch from './LanguageSwitch'
import { useFavoritesStore } from '../store/favoritesStore'

function Header() {
  const { t } = useTranslation()
  const favoritesCount = useFavoritesStore((state) => state.routeIds.length)

  return (
    <header className="header">
      <div className="container header-inner">
        <Link to="/" className="logo">
          <span className="logo-icon">
            <Icon name="walk" />
          </span>

          <span>
            Theme<span>Trail</span>
          </span>
        </Link>

        <nav className="header-right" aria-label={t('header.navLabel')}>
          <Link to="/routes">{t('header.routes')}</Link>

          <a href="/#themes">{t('header.themes')}</a>

          <Link to="/builder" className="header-builder">
            <Icon name="route" />
            <span className="header-builder-label">{t('header.builder')}</span>
          </Link>

          <Link to="/favorites" className="header-favorites">
            <Icon name="heart" />
            <span className="header-favorites-label">
              {t('header.favorites')}
            </span>{' '}
            {favoritesCount > 0 && (
              <span className="favorites-badge">{favoritesCount}</span>
            )}
          </Link>

          <CitySelect />

          <LanguageSwitch />
        </nav>
      </div>
    </header>
  )
}

export default Header
