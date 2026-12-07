import { render, screen, within } from '@testing-library/react'
import { HttpResponse, http } from 'msw'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { describe, expect, it } from 'vitest'

import { problemDetails, routes } from '../mocks/fixtures'
import { server } from '../mocks/server'
import RoutePage from './RoutePage'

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
})
