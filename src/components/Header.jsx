import { Link } from 'react-router-dom'

import CitySelect from './CitySelect'
import Icon from './Icon'

function Header() {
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

        <nav className="header-right" aria-label="Основная навигация">
          <Link to="/routes">Маршруты</Link>

          <a href="/#themes">Тематические маршруты</a>

          <CitySelect />
        </nav>
      </div>
    </header>
  )
}

export default Header
