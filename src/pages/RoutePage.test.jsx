import { render, screen, within } from '@testing-library/react'
import { HttpResponse, http } from 'msw'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { describe, expect, it, vi } from 'vitest'

import { problemDetails, routePaths, routes } from '../mocks/fixtures'
import { server } from '../mocks/server'
import RoutePage from './RoutePage'

// Leaflet needs real layout, so the map is replaced by a stub that exposes the
// props contract; the real map is covered by the Playwright test.
vi.mock('../components/RouteMap', () => ({
  default: ({ places, line, selectedId, onSelect }) => (
    <div role="region" aria-label="Карта (заглушка)" data-line={line.kind}>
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
    it('renders a marker per place with coordinates, the path and its attribution', async () => {
      renderRoutePage('/routes/1')

      const map = await screen.findByRole('region', {
        name: 'Карта (заглушка)',
      })
      expect(within(map).getAllByRole('button')).toHaveLength(4)
      expect(map).toHaveAttribute('data-line', 'path')
      expect(screen.getByText(/Routing © FOSSGIS \/ OSRM/)).toBeInTheDocument()
      // Path values win over route values.
      expect(screen.getByText('1,5 км')).toBeInTheDocument()
      expect(screen.getByText('22 мин')).toBeInTheDocument()
      expect(routePaths[1].distanceMeters).toBe(1480)
    })

    it('draws an approximate line and labels it when the path is null', async () => {
      renderRoutePage('/routes/2')

      const map = await screen.findByRole('region', {
        name: 'Карта (заглушка)',
      })
      expect(map).toHaveAttribute('data-line', 'approximate')
      expect(screen.getByText(/приблизительная прямая/)).toBeInTheDocument()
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
