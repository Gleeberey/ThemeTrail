import { useEffect, useRef } from 'react'
import { Route, Routes, useLocation } from 'react-router-dom'

import HomePage from './pages/HomePage'
import RoutesPage from './pages/RoutesPage'
import RoutePage from './pages/RoutePage'
import FavoritesPage from './pages/FavoritesPage'
import BuilderPage from './pages/BuilderPage'
import AboutPage from './pages/AboutPage'

// Moves keyboard/screen-reader focus to the page content after navigation.
function useFocusOnNavigation() {
  const { pathname } = useLocation()
  const isFirstRender = useRef(true)

  useEffect(() => {
    if (isFirstRender.current) {
      isFirstRender.current = false
      return
    }

    document.getElementById('main')?.focus({ preventScroll: true })
    window.scrollTo(0, 0)
  }, [pathname])
}

function App() {
  useFocusOnNavigation()

  return (
    <Routes>
      <Route path="/" element={<HomePage />} />
      <Route path="/routes" element={<RoutesPage />} />
      <Route path="/routes/:routeId" element={<RoutePage />} />
      <Route path="/favorites" element={<FavoritesPage />} />
      <Route path="/builder" element={<BuilderPage />} />
      <Route path="/about" element={<AboutPage />} />
    </Routes>
  )
}

export default App
