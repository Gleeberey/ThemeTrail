import { useEffect, useRef } from 'react'
import { useTranslation } from 'react-i18next'
import { Route, Routes, useLocation } from 'react-router-dom'

import HomePage from './pages/HomePage'
import RoutesPage from './pages/RoutesPage'
import RoutePage from './pages/RoutePage'
import FavoritesPage from './pages/FavoritesPage'
import BuilderPage from './pages/BuilderPage'
import AboutPage from './pages/AboutPage'
import OfflineNotice from './components/OfflineNotice'

// Moves keyboard/screen-reader focus to the page content after navigation.
function useFocusOnNavigation() {
  const { pathname } = useLocation()
  const lastPathname = useRef(pathname)

  useEffect(() => {
    // Compared with the last path, so StrictMode's second effect run on the
    // first render does not steal focus from the skip link.
    if (lastPathname.current === pathname) return
    lastPathname.current = pathname

    document.getElementById('main')?.focus({ preventScroll: true })
    window.scrollTo(0, 0)
  }, [pathname])
}

function SkipLink() {
  const { t } = useTranslation()

  const skip = (event) => {
    const main = document.getElementById('main')
    if (!main) return
    event.preventDefault()
    main.focus()
    main.scrollIntoView?.()
  }

  return (
    <a className="skip-link" href="#main" onClick={skip}>
      {t('a11y.skipToContent')}
    </a>
  )
}

function App() {
  useFocusOnNavigation()

  return (
    <>
      <SkipLink />
      <OfflineNotice />
      <Routes>
        <Route path="/" element={<HomePage />} />
        <Route path="/routes" element={<RoutesPage />} />
        <Route path="/routes/:routeId" element={<RoutePage />} />
        <Route path="/favorites" element={<FavoritesPage />} />
        <Route path="/builder" element={<BuilderPage />} />
        <Route path="/about" element={<AboutPage />} />
      </Routes>
    </>
  )
}

export default App
