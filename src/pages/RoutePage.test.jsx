import { act, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { HttpResponse, http } from 'msw'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { problemDetails, routePaths, routes } from '../mocks/fixtures'
import { server } from '../mocks/server'
import RoutePage from './RoutePage'

// Leaflet needs real layout, so the map is replaced by a stub that exposes the
// props contract; the real map is covered by the Playwright test.
vi.mock('../components/RouteMap', () => ({
  default: ({
    places,
    line,
    footLinks = [],
    userPosition,
    selectedId,
    onSelect,
  }) => (
    <div
      role="region"
      aria-label="Карта (заглушка)"
      data-line={line.kind}
      data-points={line.positions.length}
      data-foot-links={footLinks.length}
      data-user={userPosition ? `${userPosition.lat},${userPosition.lon}` : ''}
    >
      {places.map((place) => (
        <button
          key={place.id}
          type="button"
          data-testid={`marker-${place.number}`}
          data-selected={place.id === selectedId}
          onClick={() => onSelect(place.id)}
        >
          marker {place.number}
        </button>
      ))}
    </div>
  ),
}))

function renderRoutePage(path) {
  render(
    <MemoryRouter initialEntries={[path]}>
      <Routes>
        <Route path="/routes/:routeId" element={<RoutePage />} />
      </Routes>
    </MemoryRouter>,
  )
}

function directionsFailWith(status, message = 'Request failed') {
  server.use(
    http.get('*/api/routes/:id/directions', () =>
      HttpResponse.json(problemDetails(status, message), { status }),
    ),
  )
}

function failWith(status, message = 'Request failed') {
  server.use(
    http.get('*/api/routes/:id', () =>
      HttpResponse.json(problemDetails(status, message), { status }),
    ),
  )
}

describe('RoutePage', () => {
  it('requests the route by its id and shows its places in visit order', async () => {
    const requested = []
    const route = {
      ...routes[0],
      title: 'Тестовый маршрут',
      // Deliberately shuffled: the page must order by visitOrder.
      places: [
        { ...routes[0].places[0], id: 101, name: 'Третье', visitOrder: 3 },
        { ...routes[0].places[1], id: 102, name: 'Первое', visitOrder: 1 },
        { ...routes[0].places[2], id: 103, name: 'Второе', visitOrder: 2 },
      ],
    }
    server.use(
      http.get('*/api/routes/:id', ({ params }) => {
        requested.push(params.id)
        return HttpResponse.json(route)
      }),
    )

    renderRoutePage('/routes/1')

    expect(
      await screen.findByRole('heading', { name: 'Тестовый маршрут' }),
    ).toBeInTheDocument()
    expect(requested).toEqual(['1'])

    const names = within(screen.getByRole('list'))
      .getAllByRole('heading', { level: 3 })
      .map((heading) => heading.textContent)
    expect(names).toEqual(['Первое', 'Второе', 'Третье'])
  })

  it('shows when the data of each place was last checked, and nothing where the date is unknown', async () => {
    renderRoutePage('/routes/1')

    const list = await screen.findByRole('list')
    await within(list).findAllByRole('heading', { level: 3 })
    const checked = within(list).getAllByText(
      'Данные проверены 9 декабря 2026 г.',
    )
    expect(checked).toHaveLength(3)
    expect(checked[0]).toHaveAttribute(
      'datetime',
      '2026-12-09T15:41:58.332911+00:00',
    )
    expect(within(list).getAllByRole('listitem')).toHaveLength(4)
  })

  it('keeps the heading order: a hidden h2 names the list of stops', async () => {
    renderRoutePage('/routes/1')

    const list = await screen.findByRole('list', { name: 'Места маршрута' })
    expect(
      screen.getByRole('heading', { level: 2, name: 'Места маршрута' }),
    ).toHaveClass('visually-hidden')
    expect(
      within(list).getAllByRole('heading', { level: 3 }).length,
    ).toBeGreaterThan(0)
  })

  it('tolerates additional fields in the route payload', async () => {
    server.use(
      http.get('*/api/routes/:id', () =>
        HttpResponse.json({
          ...routes[0],
          attribution: 'CC BY-SA',
          sourceUrl: 'https://example.org',
          places: routes[0].places.map((place) => ({
            ...place,
            latitude: 54.68,
            longitude: 25.28,
            license: 'CC0',
          })),
        }),
      ),
    )

    renderRoutePage('/routes/1')

    expect(
      await screen.findByRole('heading', { name: routes[0].title }),
    ).toBeInTheDocument()
  })

  it('shows a loading state before the data arrives', async () => {
    renderRoutePage('/routes/1')

    expect(screen.getByText('Загрузка маршрута...')).toBeInTheDocument()
    await screen.findByRole('heading', { name: routes[0].title })
  })

  it('shows a not-found message with a link back for an unknown route', async () => {
    renderRoutePage('/routes/9999')

    expect(await screen.findByText('Маршрут не найден.')).toBeInTheDocument()
    expect(
      screen.getByRole('link', { name: 'Вернуться к маршрутам' }),
    ).toHaveAttribute('href', '/routes')
  })

  it.each([
    [401, 'Не удалось загрузить данные: требуется авторизация.'],
    [403, 'У вас нет доступа к этим данным.'],
    [404, 'Маршрут не найден.'],
    [500, 'На сервере произошла ошибка. Попробуйте позже.'],
  ])('maps HTTP %i to a Russian message', async (status, message) => {
    failWith(status)

    renderRoutePage('/routes/1')

    expect(await screen.findByText(message)).toBeInTheDocument()
  })

  it('offers a retry after a server error and recovers', async () => {
    failWith(500)
    renderRoutePage('/routes/1')
    await screen.findByText('На сервере произошла ошибка. Попробуйте позже.')

    server.resetHandlers()
    const { default: userEvent } = await import('@testing-library/user-event')
    await userEvent
      .setup()
      .click(screen.getByRole('button', { name: 'Повторить' }))

    expect(
      await screen.findByRole('heading', { name: routes[0].title }),
    ).toBeInTheDocument()
  })

  it('handles network errors', async () => {
    server.use(http.get('*/api/routes/:id', () => HttpResponse.error()))

    renderRoutePage('/routes/1')

    expect(
      await screen.findByText(
        'Не удалось подключиться к серверу. Проверьте соединение.',
      ),
    ).toBeInTheDocument()
  })

  describe('map', () => {
    it('falls back to the stored walking path when directions are unavailable', async () => {
      directionsFailWith(503, 'Directions are temporarily unavailable.')
      renderRoutePage('/routes/1')

      const map = await screen.findByRole('region', {
        name: 'Карта (заглушка)',
      })
      expect(within(map).getAllByRole('button')).toHaveLength(4)
      expect(map).toHaveAttribute('data-line', 'path')
      expect(
        await screen.findByText(/Routing © FOSSGIS \/ OSRM/),
      ).toBeInTheDocument()
      // Path values win over route values.
      expect(screen.getByText('1,5 км')).toBeInTheDocument()
      expect(screen.getByText('22 мин')).toBeInTheDocument()
      expect(routePaths[1].distanceMeters).toBe(1480)
    })

    it('draws an approximate line and labels it when the path is null and directions fail', async () => {
      directionsFailWith(503)
      renderRoutePage('/routes/2')

      const map = await screen.findByRole('region', {
        name: 'Карта (заглушка)',
      })
      expect(
        await screen.findByText(/приблизительная прямая/),
      ).toBeInTheDocument()
      expect(map).toHaveAttribute('data-line', 'approximate')
      expect(screen.queryByText(/FOSSGIS/)).not.toBeInTheDocument()
    })

    it('syncs the list and the markers in both directions', async () => {
      const user = (await import('@testing-library/user-event')).default.setup()
      renderRoutePage('/routes/1')
      await screen.findByRole('region', { name: 'Карта (заглушка)' })

      const items = within(
        screen.getByRole('list', { name: 'Места маршрута' }),
      ).getAllByRole('listitem')

      await user.click(
        within(items[1]).getByRole('button', { name: /Башня Гедимина/ }),
      )
      expect(screen.getByTestId('marker-2')).toHaveAttribute(
        'data-selected',
        'true',
      )
      expect(items[1]).toHaveAttribute('aria-current', 'true')

      await user.click(screen.getByTestId('marker-3'))
      expect(items[2]).toHaveAttribute('aria-current', 'true')
      expect(items[1]).not.toHaveAttribute('aria-current')
    })

    it('shows image attribution with author, license link and source link', async () => {
      renderRoutePage('/routes/1')
      await screen.findByRole('region', { name: 'Карта (заглушка)' })

      expect(screen.getByText(/Mock Author 1/)).toBeInTheDocument()
      const license = screen.getAllByRole('link', { name: 'CC BY-SA 4.0' })[0]
      expect(license).toHaveAttribute(
        'href',
        'https://creativecommons.org/licenses/by-sa/4.0/',
      )
      expect(
        screen.getAllByRole('link', { name: 'источник фото' })[0],
      ).toHaveAttribute(
        'href',
        expect.stringContaining('commons.wikimedia.org'),
      )
    })

    it('keeps places without coordinates in the list with a note and skips them on the map', async () => {
      const route = {
        ...routes[0],
        path: null,
        places: routes[0].places.map((place, index) =>
          index === 1 ? { ...place, latitude: null, longitude: null } : place,
        ),
      }
      server.use(http.get('*/api/routes/:id', () => HttpResponse.json(route)))

      renderRoutePage('/routes/1')

      const map = await screen.findByRole('region', {
        name: 'Карта (заглушка)',
      })
      expect(within(map).getAllByRole('button')).toHaveLength(3)
      expect(screen.queryByTestId('marker-2')).not.toBeInTheDocument()
      expect(screen.getByText('нет координат')).toBeInTheDocument()
      expect(screen.getByText('Башня Гедимина')).toBeInTheDocument()
    })

    it('shows a message instead of a map when no place has coordinates', async () => {
      const route = {
        ...routes[0],
        places: routes[0].places.map((place) => ({
          ...place,
          latitude: null,
          longitude: null,
        })),
      }
      server.use(http.get('*/api/routes/:id', () => HttpResponse.json(route)))

      renderRoutePage('/routes/1')

      expect(await screen.findByText(/карта недоступна/)).toBeInTheDocument()
      expect(
        screen.queryByRole('region', { name: 'Карта (заглушка)' }),
      ).not.toBeInTheDocument()
    })
  })
})

describe('RoutePage travel modes', () => {
  function captureDirections() {
    const requested = []
    server.events.on('request:start', ({ request }) => {
      if (request.url.includes('/directions')) requested.push(request.url)
    })
    return requested
  }

  it('shows computed walking directions by default with legs between stops', async () => {
    renderRoutePage('/routes/1')

    expect(await screen.findByText(/^Пешеходный маршрут\./)).toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'Пешком' })).toBeChecked()
    expect(screen.getAllByText(/До следующей точки/).length).toBeGreaterThan(0)
    expect(screen.queryByText(/без учёта пробок/)).not.toBeInTheDocument()
  })

  it('switches to driving, requests the car profile and keeps the places', async () => {
    const user = (await import('@testing-library/user-event')).default.setup()
    const requested = captureDirections()
    renderRoutePage('/routes/1')
    await screen.findByText(/^Пешеходный маршрут\./)

    await user.click(screen.getByRole('radio', { name: 'Авто' }))

    expect(await screen.findByText(/без учёта пробок/)).toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'Авто' })).toBeChecked()
    expect(requested.at(-1)).toMatch(
      /\/api\/routes\/1\/directions\?mode=driving$/,
    )
    // The mock marks the second stop as "finish on foot".
    expect(screen.getByText(/Подъезда к месту нет/)).toBeInTheDocument()
    expect(
      screen.getByRole('region', { name: 'Карта (заглушка)' }),
    ).toHaveAttribute('data-foot-links', '1')
    expect(
      within(screen.getByRole('list', { name: 'Места маршрута' })).getAllByRole(
        'listitem',
      ),
    ).toHaveLength(routes[0].places.length)
  })

  it('opens the mode from the URL and ignores unknown modes', async () => {
    const requested = captureDirections()
    renderRoutePage('/routes/1?mode=cycling')
    expect(
      await screen.findByText(/^Велосипедный маршрут\./),
    ).toBeInTheDocument()
    expect(requested.at(-1)).toMatch(/mode=cycling$/)
  })

  it('falls back to walking for an unknown mode in the URL', async () => {
    renderRoutePage('/routes/1?mode=helicopter')
    expect(await screen.findByText(/^Пешеходный маршрут\./)).toBeInTheDocument()
    expect(screen.getByRole('radio', { name: 'Пешком' })).toBeChecked()
  })

  it('explains a missing route and draws no line instead of a straight one', async () => {
    directionsFailWith(
      404,
      'No driving route connects the places of this route.',
    )
    renderRoutePage('/routes/1?mode=driving')

    expect(
      await screen.findByText(
        /Автомобильный маршрут между этими местами не найден/,
      ),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('region', { name: 'Карта (заглушка)' }),
    ).toHaveAttribute('data-line', 'none')
    expect(
      screen.queryByRole('button', { name: 'Повторить' }),
    ).not.toBeInTheDocument()
  })

  it('reports an unavailable provider and retries on request', async () => {
    const user = (await import('@testing-library/user-event')).default.setup()
    directionsFailWith(503)
    renderRoutePage('/routes/1?mode=cycling')

    expect(
      await screen.findByText(/сервис маршрутизации временно недоступен/),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('region', { name: 'Карта (заглушка)' }),
    ).toHaveAttribute('data-line', 'none')

    server.resetHandlers()
    await user.click(screen.getByRole('button', { name: 'Повторить' }))
    expect(
      await screen.findByText(/^Велосипедный маршрут\./),
    ).toBeInTheDocument()
  })

  it('shows the last selected mode when an older answer arrives later', async () => {
    const user = (await import('@testing-library/user-event')).default.setup()
    let releaseWalking
    const walkingGate = new Promise((resolve) => {
      releaseWalking = resolve
    })
    server.use(
      http.get('*/api/routes/:id/directions', async ({ request }) => {
        const mode = new URL(request.url).searchParams.get('mode') ?? 'walking'
        if (mode === 'walking') await walkingGate
        return HttpResponse.json({
          routeId: 1,
          mode,
          distanceMeters: mode === 'walking' ? 1000 : 9000,
          durationSeconds: 600,
          coordinates: [
            [54.68, 25.28],
            [54.69, 25.29],
          ],
          legs: [],
          stops: [],
          skippedPlaces: 0,
          trafficAware: false,
          provider: 'FOSSGIS OSRM',
          attribution: 'Routing © FOSSGIS / OSRM',
        })
      }),
    )
    renderRoutePage('/routes/1')
    await screen.findByRole('region', { name: 'Карта (заглушка)' })

    await user.click(screen.getByRole('radio', { name: 'Велосипед' }))
    expect(await screen.findByText('9 км')).toBeInTheDocument()

    await act(async () => releaseWalking())
    expect(screen.getByText('9 км')).toBeInTheDocument()
    expect(screen.queryByText('1 км')).not.toBeInTheDocument()
    expect(screen.getByText(/^Велосипедный маршрут\./)).toBeInTheDocument()
  })
})

describe('RoutePage geolocation', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
  })

  function stubGeolocation(result) {
    const getCurrentPosition = vi.fn((ok, fail) => {
      if (result.error) fail({ code: result.error })
      else ok({ coords: { ...result, accuracy: 25 } })
    })
    vi.stubGlobal('navigator', {
      ...navigator,
      geolocation: { getCurrentPosition },
    })
    return getCurrentPosition
  }

  const locateButton = () =>
    screen.findByRole('button', { name: 'Показать моё местоположение' })

  it('does not ask for the position on load', async () => {
    const getCurrentPosition = stubGeolocation({
      latitude: 54.6872,
      longitude: 25.2797,
    })
    renderRoutePage('/routes/1')
    await locateButton()
    expect(getCurrentPosition).not.toHaveBeenCalled()
    expect(screen.getByText(/никуда не отправляется/)).toBeInTheDocument()
  })

  it('shows the nearest stop, selects it on click and hides the location', async () => {
    const user = userEvent.setup()
    stubGeolocation({ latitude: 54.6858, longitude: 25.2879 })
    renderRoutePage('/routes/1')

    await user.click(await locateButton())

    const first = routes[0].places[0].name
    const button = await screen.findByRole('button', { name: first })
    expect(button.closest('p')).toHaveTextContent(
      /Ближайшая остановка: .+, ~\d+ м по прямой/,
    )
    expect(screen.getByRole('region', { name: /заглушка/ })).toHaveAttribute(
      'data-user',
      '54.6858,25.2879',
    )

    await user.click(button)
    expect(
      document.querySelector('.route-stop[aria-current="true"]'),
    ).toHaveTextContent(first)

    await user.click(
      screen.getByRole('button', { name: 'Скрыть моё местоположение' }),
    )
    expect(screen.queryByText(/Ближайшая остановка/)).toBeNull()
    expect(screen.getByRole('region', { name: /заглушка/ })).toHaveAttribute(
      'data-user',
      '',
    )
  })

  it('notes how far the user is from a distant route', async () => {
    const user = userEvent.setup()
    stubGeolocation({ latitude: 56.9475, longitude: 24.1069 })
    renderRoutePage('/routes/1')

    await user.click(await locateButton())

    expect(
      await screen.findByText(/Вы находитесь в \d+ км от этого маршрута/),
    ).toBeInTheDocument()
  })

  it.each([
    [1, /Разрешите его для этого сайта в настройках браузера/],
    [2, /Не удалось определить местоположение/],
    [3, /заняло слишком много времени/],
  ])('explains geolocation error %i', async (code, message) => {
    const user = userEvent.setup()
    stubGeolocation({ error: code })
    renderRoutePage('/routes/1')

    await user.click(await locateButton())

    expect(await screen.findByText(message)).toBeInTheDocument()
    expect(screen.queryByText(/Ближайшая остановка/)).toBeNull()
  })

  it('explains that geolocation is unsupported', async () => {
    const user = userEvent.setup()
    vi.stubGlobal('navigator', { ...navigator, geolocation: undefined })
    renderRoutePage('/routes/1')

    await user.click(await locateButton())

    expect(
      await screen.findByText(/не поддерживает геолокацию/),
    ).toBeInTheDocument()
  })

  it('links to the route builder with the stops in order and the current mode', async () => {
    const user = userEvent.setup()
    renderRoutePage('/routes/1')

    const link = await screen.findByRole('link', {
      name: 'Начать с этого маршрута',
    })
    const ids = routes[0].places.map((place) => place.id).join(',')
    expect(link).toHaveAttribute('href', `/builder?places=${ids}&mode=walking`)

    await user.click(screen.getByRole('radio', { name: 'Велосипед' }))
    expect(link).toHaveAttribute('href', `/builder?places=${ids}&mode=cycling`)
  })

  it('hides the builder link when fewer than two stops have coordinates', async () => {
    server.use(
      http.get('*/api/routes/:id', () =>
        HttpResponse.json({
          ...routes[0],
          places: routes[0].places.slice(0, 1),
        }),
      ),
    )
    renderRoutePage('/routes/1')

    await screen.findByRole('heading', { level: 1 })
    expect(
      screen.queryByRole('link', { name: 'Начать с этого маршрута' }),
    ).toBeNull()
  })
})
