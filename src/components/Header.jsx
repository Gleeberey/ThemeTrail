import { useTranslation } from 'react-i18next'
import { Link } from 'react-router-dom'

import CitySelect from './CitySelect'
import Icon from './Icon'
import LanguageSwitch from './LanguageSwitch'

function Header() {
  const { t } = useTranslation()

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

          <CitySelect />

          <LanguageSwitch />
        </nav>
      </div>
    </header>
  )
}

export default Header
