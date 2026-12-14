import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { HttpResponse, http } from 'msw'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, describe, expect, it, vi } from 'vitest'

import {
  cities,
  problemDetails,
  routes,
  weatherFixture,
} from '../mocks/fixtures'
import { server } from '../mocks/server'
import HomePage from './HomePage'

const vilniusRoutes = routes.filter((route) => route.cityId === 1)
const rigaRoutes = routes.filter((route) => route.cityId === 2)
const byOrder = (route) =>
  [...route.places].sort((a, b) => a.visitOrder - b.visitOrder)
const bySlug = (list, slug) => list.find((route) => route.themeSlug === slug)

function renderHome() {
  return render(
    <MemoryRouter>
      <HomePage />
    </MemoryRouter>,
  )
}

const heading1 = () => screen.getByRole('heading', { level: 1 })
const themeTitles = () =>
  [...document.querySelectorAll('.themes-grid .theme-card h3')].map(
    (h) => h.textContent,
  )
const placeNames = () =>
  within(document.querySelector('.places-grid'))
    .getAllByRole('heading', { level: 3 })
    .map((h) => h.textContent)

async function waitForRoute(route) {
  await screen.findByRole('heading', { level: 2, name: route.title })
}

describe('HomePage', () => {
  it('shows the routes, themes and places of the default city from the API', async () => {
    renderHome()
    const [first] = vilniusRoutes

    await waitForRoute(first)

    expect(heading1()).toHaveTextContent('Откройте Вильнюс')
    // Without a city profile the hero shows the cover of the history route.
    expect(document.querySelector('.hero-image img')).toHaveAttribute(
      'src',
      bySlug(vilniusRoutes, 'history').imageUrl,
    )
    expect(document.querySelector('.hero-city-description')).toBeNull()
    expect(themeTitles()).toEqual(vilniusRoutes.map((route) => route.title))
    expect(placeNames()).toEqual(byOrder(first).map((place) => place.name))
    expect(document.querySelector('.walking-pill')).toHaveTextContent(
      `${first.places.length} места`,
    )
  })

  it('updates hero, themes, route and places when another city is selected', async () => {
    const user = userEvent.setup()
    renderHome()
    await waitForRoute(vilniusRoutes[0])

    await user.selectOptions(screen.getByLabelText('Город'), 'Riga')

    const rigaHistory = bySlug(rigaRoutes, 'history')
    await waitForRoute(rigaHistory)

    expect(heading1()).toHaveTextContent('Откройте Ригу')
    expect(screen.getByText(/познакомьтесь с Ригой/)).toBeInTheDocument()
    expect(
      screen.getByText(/Рига — город, который хочется узнать/),
    ).toBeInTheDocument()

    // Riga has a city profile: its own photo, attribution and description.
    const riga = cities.find((city) => city.name === 'Riga')
    expect(document.querySelector('.hero-image img')).toHaveAttribute(
      'src',
      riga.imageUrl,
    )
    expect(document.querySelector('.hero-image img')).toHaveAttribute(
      'alt',
      'Рига',
    )
    expect(document.querySelector('.hero-attribution')).toHaveTextContent(
      'Diego Delso',
    )
    expect(document.querySelector('.hero-city-description')).toHaveTextContent(
      'основанная в 1201 году',
    )

    expect(themeTitles()).toEqual(rigaRoutes.map((route) => route.title))
    expect(placeNames()).toEqual(byOrder(rigaHistory).map((p) => p.name))
    expect(document.querySelector('main')).not.toHaveTextContent('Вильнюс')
  })

  it('loads the weather of the selected city and reloads it on a city change', async () => {
    const user = userEvent.setup()
    const requested = []
    server.use(
      http.get('*/api/weather', ({ request }) => {
        const cityId = Number(new URL(request.url).searchParams.get('cityId'))
        requested.push(cityId)
        return HttpResponse.json(weatherFixture(cityId))
      }),
    )
    renderHome()

    expect(
      await screen.findByRole('region', { name: 'Погода: Вильнюс' }),
    ).toHaveTextContent('Пасмурно')

    await user.selectOptions(screen.getByLabelText('Город'), 'Riga')

    expect(
      await screen.findByRole('region', { name: 'Погода: Рига' }),
    ).toHaveTextContent('Пасмурно')
    expect(requested).toEqual([1, 2])
  })

  it('keeps the chosen theme when the city changes', async () => {
    const user = userEvent.setup()
    renderHome()
    await waitForRoute(vilniusRoutes[0])

    const vilniusHeritage = bySlug(vilniusRoutes, 'heritage')
    await user.click(
      screen.getByRole('button', { name: new RegExp(vilniusHeritage.title) }),
    )
    await waitForRoute(vilniusHeritage)

    await user.selectOptions(screen.getByLabelText('Город'), 'Riga')

    const rigaHeritage = bySlug(rigaRoutes, 'heritage')
    await waitForRoute(rigaHeritage)
    expect(
      screen.getByRole('button', { name: new RegExp(rigaHeritage.title) }),
    ).toHaveAttribute('aria-pressed', 'true')
    expect(placeNames()).toEqual(byOrder(rigaHeritage).map((p) => p.name))
  })

  it('links the selected route to its full page with the map', async () => {
    renderHome()
    const [first] = vilniusRoutes
    await waitForRoute(first)

    expect(
      screen.getByRole('link', { name: /Открыть маршрут на карте/ }),
    ).toHaveAttribute('href', `/routes/${first.id}`)
  })

  it('shows the photo licences of the places', async () => {
    renderHome()
    await waitForRoute(vilniusRoutes[0])

    const attributed = byOrder(vilniusRoutes[0]).filter(
      (place) => place.imageAttribution,
    )
    expect(attributed.length).toBeGreaterThan(0)

    const grid = document.querySelector('.places-grid')
    for (const place of attributed) {
      expect(grid).toHaveTextContent(place.imageAttribution.author)
    }
  })

  it('shows an error with retry when the routes of the city cannot be loaded', async () => {
    const user = userEvent.setup()
    server.use(
      http.get('*/api/routes', () =>
        HttpResponse.json(problemDetails(503, 'Unavailable'), { status: 503 }),
      ),
    )
    renderHome()

    expect(await screen.findByRole('alert')).toBeInTheDocument()
    expect(document.querySelector('.themes-grid')).toBeNull()

    server.resetHandlers()
    await user.click(screen.getByRole('button', { name: 'Повторить' }))
    await waitForRoute(vilniusRoutes[0])
  })

  it('shows an empty state for a city without routes', async () => {
    server.use(http.get('*/api/routes', () => HttpResponse.json([])))
    renderHome()

    expect(
      await screen.findByText('Для этого города пока нет маршрутов.'),
    ).toBeInTheDocument()
    await waitFor(() =>
      expect(document.querySelector('.places-grid')).toBeNull(),
    )
  })
})

describe('HomePage nearest city', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
  })

  function stubPosition(latitude, longitude) {
    const getCurrentPosition = vi.fn((ok) =>
      ok({ coords: { latitude, longitude, accuracy: 50 } }),
    )
    vi.stubGlobal('navigator', {
      ...navigator,
      geolocation: { getCurrentPosition },
    })
    return getCurrentPosition
  }

  function withCoordinates() {
    server.use(
      http.get('*/api/cities', () =>
        HttpResponse.json([
          { ...cities[0], latitude: 54.6872, longitude: 25.2797 },
          cities[1],
        ]),
      ),
    )
  }

  it('selects the nearest city only after the button is pressed', async () => {
    const user = userEvent.setup()
    const getCurrentPosition = stubPosition(56.95, 24.11)
    withCoordinates()
    renderHome()
    await waitForRoute(vilniusRoutes[0])
    expect(getCurrentPosition).not.toHaveBeenCalled()

    await user.click(screen.getByRole('button', { name: 'Ближайший город' }))

    expect(await screen.findByText('Ближайший город: Рига')).toBeInTheDocument()
    await waitFor(() => expect(heading1()).toHaveTextContent('Откройте Ригу'))
  })

  it('still selects a far city but says how far it is', async () => {
    const user = userEvent.setup()
    stubPosition(40.4168, -3.7038)
    withCoordinates()
    renderHome()
    await waitForRoute(vilniusRoutes[0])

    await user.click(screen.getByRole('button', { name: 'Ближайший город' }))

    expect(
      await screen.findByText(/Ближайший город в каталоге — .+ \(.+ от вас\)/),
    ).toBeInTheDocument()
  })

  it('shows a message when location is denied', async () => {
    const user = userEvent.setup()
    vi.stubGlobal('navigator', {
      ...navigator,
      geolocation: { getCurrentPosition: (ok, fail) => fail({ code: 1 }) },
    })
    renderHome()
    await waitForRoute(vilniusRoutes[0])

    await user.click(screen.getByRole('button', { name: 'Ближайший город' }))

    expect(
      await screen.findByText(/Доступ к местоположению заблокирован/),
    ).toBeInTheDocument()
  })
})
