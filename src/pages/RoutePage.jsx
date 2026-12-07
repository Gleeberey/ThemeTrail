import { Link, useParams } from 'react-router-dom'
import '../App.css'
import Header from '../components/Header'
import Footer from '../components/Footer'
import PlaceCard from '../components/PlaceCard'
import ErrorState from '../components/ErrorState'
import LoadingState from '../components/LoadingState'
import Icon from '../components/Icon'
import { useApiQuery } from '../hooks/useApiQuery'
import { getRoute } from '../services/routeService'

function RoutePage() {
  const { routeId } = useParams()

  const {
    data: route,
    error,
    isLoading,
    reload,
  } = useApiQuery(`route:${routeId}`, (signal) => getRoute(routeId, { signal }))

  const places = route
    ? [...route.places].sort((a, b) => a.visitOrder - b.visitOrder)
    : []

  return (
    <div className="app">
      <Header />

      <main className="container" id="main" tabIndex={-1}>
        <section className="route-section">
          {isLoading && <LoadingState>Загрузка маршрута...</LoadingState>}

          {!isLoading && error && (
            <ErrorState
              error={error}
              notFoundMessage="Маршрут не найден."
              onRetry={reload}
              backTo={{ to: '/routes', label: 'Вернуться к маршрутам' }}
            />
          )}

          {!isLoading && !error && route && (
            <>
              <div className="route-header">
                <div>
                  <span className="route-label">ТЕМАТИЧЕСКИЙ МАРШРУТ</span>

                  <h1>{route.title}</h1>

                  <p>{route.description}</p>

                  <div className="route-meta">
                    <span>{route.cityName}</span>
                    <span>{places.length} мест</span>
                    {route.durationMinutes && (
                      <span>{route.durationMinutes} мин</span>
                    )}
                  </div>
                </div>

                <span className="walking-pill">
                  <Icon name="walk" />
                  Пешком
                </span>
              </div>

              {places.length > 0 ? (
                <ol className="places-grid">
                  {places.map((place, index) => (
                    <PlaceCard key={place.id} place={place} index={index} />
                  ))}
                </ol>
              ) : (
                <div className="empty-state">
                  В этом маршруте пока нет мест.
                </div>
              )}

              <div style={{ marginTop: '32px' }}>
                <Link to="/routes" className="hero-button">
                  Все маршруты
                </Link>
              </div>
            </>
          )}
        </section>
      </main>

      <Footer />
    </div>
  )
}

export default RoutePage
