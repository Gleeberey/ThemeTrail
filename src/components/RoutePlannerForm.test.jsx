// @vitest-environment jsdom

import '@testing-library/jest-dom/vitest'
import {
  cleanup,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { HttpResponse, http } from 'msw'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, beforeEach, describe, expect, test, vi } from 'vitest'

import RoutePlannerForm from './RoutePlannerForm'
import { routes } from '../mocks/fixtures'
import { server } from '../mocks/server'
import { useRoutePreferencesStore } from '../store/routePreferencesStore'

// The lazy maps are not under test here; Leaflet needs a real layout.
vi.mock('./RouteMap', () => ({
  default: ({ places, start }) => (
    <div data-testid="route-map">
      {start && <span>start {start.latitude}</span>}
      {places.map((place) => (
        <span key={place.id}>marker {place.name}</span>
      ))}
    </div>
  ),
}))
vi.mock('./StartPointMap', () => ({
  default: ({ onPick }) => (
    <button
      type="button"
      onClick={() => onPick({ latitude: 54.6866, longitude: 25.2866 })}
    >
      pick on map
    </button>
  ),
}))

const vilniusHistory = routes[0]
const firstPlace = [...vilniusHistory.places].sort(
  (a, b) => a.visitOrder - b.visitOrder,
)[0]

function renderForm() {
  return render(
    <MemoryRouter>
      <RoutePlannerForm />
    </MemoryRouter>,
  )
}

async function submitForm(user) {
  const submit = screen.getByRole('button', { name: /Рассчитать прогулку/i })
  await waitFor(() => expect(submit).toBeEnabled())
  await user.click(submit)
}

async function chooseStartPlace(user, name = firstPlace.name) {
  const select = screen.getByLabelText('Место, откуда начать')
  await screen.findByRole('option', { name })
  await user.selectOptions(select, name)
}

/** Captures bodies of POST /api/routes/plan (the default handler still answers). */
function capturePlanBodies() {
  const bodies = []
  server.events.on('request:start', async ({ request }) => {
    if (new URL(request.url).pathname === '/api/routes/plan') {
      bodies.push(await request.clone().json())
    }
  })
  return bodies
}

function answerPlan(status, body) {
  server.use(
    http.post('*/api/routes/plan', () =>
      HttpResponse.json(body, {
        status,
        headers: {
          'Content-Type':
            status === 200 ? 'application/json' : 'application/problem+json',
        },
      }),
    ),
  )
}

const plannedWalk = {
  cityId: 1,
  themeId: 1,
  budgetMinutes: 120,
  walkingMinutes: 23,
  stopMinutes: 30,
  totalMinutes: 53,
  minutesPerStop: 10,
  distanceMeters: 1840,
  approximate: false,
  notice: 'time-left',
  candidateCount: 3,
  stops: vilniusHistory.places.slice(0, 3).map((place, index) => ({
    order: index + 1,
    place,
    walkingSecondsFromPrevious: 420 + index * 60,
    distanceMetersFromPrevious: 560 + index * 60,
  })),
  coordinates: [
    [54.6858, 25.2873],
    [54.6867, 25.2905],
  ],
  provider: 'FOSSGIS OSRM',
  attribution: 'Routing © FOSSGIS / OSRM, data © OpenStreetMap contributors',
}

beforeEach(() => {
  useRoutePreferencesStore.setState({
    cityId: 1,
    cities: [
      {
        id: 1,
        name: 'Vilnius',
        countryCode: 'LT',
        latitude: 54.6872,
        longitude: 25.2797,
      },
    ],
    citiesStatus: 'loaded',
    selectedThemeSlug: 'history',
    duration: 120,
    startPoint: null,
  })
})

afterEach(() => {
  cleanup()
  server.events.removeAllListeners()
})

describe('RoutePlannerForm', () => {
  test('asks for a start point and sends no request without one', async () => {
    const user = userEvent.setup()
    const bodies = capturePlanBodies()

    renderForm()
    await submitForm(user)

    expect(
      screen.getByText('Выберите место, откуда начать прогулку.'),
    ).toBeInTheDocument()
    expect(bodies).toEqual([])
  })

  test('sends city, theme, duration and the start coordinates in the POST body', async () => {
    const user = userEvent.setup()
    const bodies = capturePlanBodies()

    renderForm()
    await chooseStartPlace(user)
    await user.selectOptions(screen.getByLabelText('Время на прогулку'), '90')
    await submitForm(user)

    await screen.findByRole('heading', { name: 'Ваша прогулка' })
    expect(bodies).toEqual([
      {
        cityId: 1,
        themeId: 1,
        durationMinutes: 90,
        start: {
          latitude: firstPlace.latitude,
          longitude: firstPlace.longitude,
        },
      },
    ])
    expect(useRoutePreferencesStore.getState().duration).toBe(90)
  })

  test('shows walking and total time apart, the stops in order and the start on the map', async () => {
    const user = userEvent.setup()
    answerPlan(200, plannedWalk)

    renderForm()
    await chooseStartPlace(user)
    await submitForm(user)

    expect(await screen.findByText(/ходьба 23 мин/)).toBeInTheDocument()
    expect(screen.getByText(/всего 53 мин из 2 ч/)).toBeInTheDocument()
    expect(
      screen.getByText(/ходьба \(23 мин\) \+ осмотр мест \(30 мин, по 10 мин/),
    ).toBeInTheDocument()
    expect(screen.getByText(/остаётся около 67 мин/)).toBeInTheDocument()

    const stops = within(
      screen.getByRole('list', { name: 'Порядок посещения' }),
    ).getAllByRole('listitem')
    expect(stops).toHaveLength(4)
    expect(stops[0]).toHaveTextContent('Старт')
    expect(stops[1]).toHaveTextContent(plannedWalk.stops[0].place.name)
    expect(stops[1]).toHaveTextContent('7 мин пешком')

    const map = await screen.findByTestId('route-map')
    expect(map).toHaveTextContent(`start ${firstPlace.latitude}`)
    expect(map).toHaveTextContent(`marker ${plannedWalk.stops[2].place.name}`)
  })

  test('opens the walk in the builder and shares a link without the start point', async () => {
    const user = userEvent.setup()
    answerPlan(200, plannedWalk)

    renderForm()
    await chooseStartPlace(user)
    await submitForm(user)

    const ids = plannedWalk.stops.map((stop) => stop.place.id).join(',')
    const link = await screen.findByRole('link', {
      name: 'Открыть в конструкторе',
    })
    expect(link).toHaveAttribute('href', `/builder?places=${ids}&mode=walking`)
    expect(link.getAttribute('href')).not.toMatch(/54\.|25\./)
    expect(screen.getByRole('button', { name: 'Скачать GPX' })).toBeEnabled()
  })

  test('marks estimated times as approximate when the routing service is down', async () => {
    const user = userEvent.setup()

    // The demo API answers with estimated (approximate) times.
    renderForm()
    await chooseStartPlace(user)
    await submitForm(user)

    expect(await screen.findByText(/время приблизительное/)).toBeInTheDocument()
  })

  test('explains a start far from the city', async () => {
    const user = userEvent.setup()
    answerPlan(422, {
      status: 422,
      title: 'Unprocessable Entity',
      reason: 'start-too-far',
      distanceMeters: 92000,
    })

    renderForm()
    await chooseStartPlace(user)
    await submitForm(user)

    expect(
      await screen.findByText(
        'Точка старта находится в 92 км от мест маршрута. Выберите старт в этом городе.',
      ),
    ).toBeInTheDocument()
  })

  test('explains a budget too short and suggests more time', async () => {
    const user = userEvent.setup()
    answerPlan(422, {
      status: 422,
      reason: 'budget-too-short',
      neededMinutes: 75,
    })

    renderForm()
    await chooseStartPlace(user)
    await submitForm(user)

    expect(
      await screen.findByText(/нужно около 75 мин. Выберите больше времени/),
    ).toBeInTheDocument()
  })

  test('explains a theme without places', async () => {
    const user = userEvent.setup()
    answerPlan(404, { status: 404, reason: 'no-places' })

    renderForm()
    await chooseStartPlace(user)
    await submitForm(user)

    expect(
      await screen.findByText(/нет мест по выбранной теме/),
    ).toBeInTheDocument()
  })

  test('shows a retryable error for a server failure and recovers on retry', async () => {
    const user = userEvent.setup()
    let calls = 0
    server.use(
      http.post('*/api/routes/plan', () => {
        calls += 1
        return calls === 1
          ? HttpResponse.json(
              { status: 500, title: 'Internal Server Error' },
              { status: 500 },
            )
          : HttpResponse.json(plannedWalk)
      }),
    )

    renderForm()
    await chooseStartPlace(user)
    await submitForm(user)

    await user.click(await screen.findByRole('button', { name: 'Повторить' }))
    expect(
      await screen.findByRole('heading', { name: 'Ваша прогулка' }),
    ).toBeInTheDocument()
  })

  test('shows a loading state while the walk is planned', async () => {
    const user = userEvent.setup()
    let release
    server.use(
      http.post('*/api/routes/plan', async () => {
        await new Promise((resolve) => {
          release = resolve
        })
        return HttpResponse.json(plannedWalk)
      }),
    )

    renderForm()
    await chooseStartPlace(user)
    await submitForm(user)

    expect(
      await screen.findByText('Рассчитываем прогулку...'),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: /Рассчитать прогулку/i }),
    ).toBeDisabled()
    release()
    expect(
      await screen.findByRole('heading', { name: 'Ваша прогулка' }),
    ).toBeInTheDocument()
  })

  test('uses my location only after an explicit click', async () => {
    const user = userEvent.setup()
    const getCurrentPosition = vi.fn((success) =>
      success({
        coords: { latitude: 54.6801, longitude: 25.2811, accuracy: 25 },
      }),
    )
    Object.defineProperty(navigator, 'geolocation', {
      configurable: true,
      value: { getCurrentPosition },
    })
    const bodies = capturePlanBodies()

    renderForm()
    await user.click(screen.getByLabelText('Моё местоположение'))
    expect(getCurrentPosition).not.toHaveBeenCalled()

    await user.click(
      screen.getByRole('button', { name: 'Определить моё местоположение' }),
    )
    expect(await screen.findByText(/точность около 25 м/)).toBeInTheDocument()
    await submitForm(user)

    await screen.findByRole('heading', { name: 'Ваша прогулка' })
    expect(bodies[0].start).toEqual({ latitude: 54.6801, longitude: 25.2811 })
    delete navigator.geolocation
  })

  test('takes the start from a click on the map', async () => {
    const user = userEvent.setup()
    const bodies = capturePlanBodies()

    renderForm()
    await user.click(screen.getByLabelText('Точка на карте'))
    await user.click(await screen.findByRole('button', { name: 'pick on map' }))
    expect(
      screen.getByText('Точка старта отмечена на карте.'),
    ).toBeInTheDocument()
    await submitForm(user)

    await screen.findByRole('heading', { name: 'Ваша прогулка' })
    expect(bodies[0].start).toEqual({ latitude: 54.6866, longitude: 25.2866 })
  })

  test('a new city clears the start point', async () => {
    const user = userEvent.setup()

    renderForm()
    await chooseStartPlace(user)
    expect(useRoutePreferencesStore.getState().startPoint).not.toBeNull()

    useRoutePreferencesStore.setState({ cityId: 2 })
    await waitFor(() =>
      expect(useRoutePreferencesStore.getState().startPoint).toBeNull(),
    )
  })
})
