import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { HttpResponse, http } from 'msw'
import { MemoryRouter, useLocation } from 'react-router-dom'
import { describe, expect, it } from 'vitest'

import { routes as allRoutes, themes } from '../mocks/fixtures'
import { server } from '../mocks/server'
import { useFavoritesStore } from '../store/favoritesStore'
import RoutesPage from './RoutesPage'

// The catalogue opens with the first city (Vilnius) selected.
const routes = allRoutes.filter((route) => route.cityId === 1)

function LocationProbe() {
  const { search } = useLocation()
  return <output data-testid="search">{search}</output>
}

function renderCatalog(path = '/routes') {
  const requests = []
  server.events.on('request:start', ({ request }) => {
    const url = new URL(request.url)
    if (url.pathname === '/api/routes') {
      requests.push(url.search)
    }
  })

  render(
    <MemoryRouter initialEntries={[path]}>
      <RoutesPage />
      <LocationProbe />
    </MemoryRouter>,
  )

  return requests
}

const titles = () =>
  within(screen.getByRole('list', { name: 'Маршруты' }))
    .getAllByRole('heading', { level: 2 })
    .map((heading) => heading.textContent)

describe('RoutesPage', () => {
  it('loads routes for the selected city and renders every card as a link', async () => {
    const requests = renderCatalog()

    expect(screen.getByText('Загрузка маршрутов...')).toBeInTheDocument()
    await screen.findByRole('list', { name: 'Маршруты' })

    expect(titles()).toEqual(routes.map((route) => route.title))
    expect(requests.at(-1)).toBe('?cityId=1&sort=id')
    expect(
      screen.getByRole('link', { name: new RegExp(routes[1].title) }),
    ).toHaveAttribute('href', `/routes/${routes[1].id}`)
  })

  it('sorts via the API and mirrors the choice in the URL', async () => {
    const user = userEvent.setup()
    const requests = renderCatalog()
    await screen.findByRole('list', { name: 'Маршруты' })

    await user.selectOptions(screen.getByLabelText('Сортировка'), 'title-desc')

    await waitFor(() =>
      expect(requests.at(-1)).toBe('?cityId=1&sort=title-desc'),
    )
    await waitFor(() =>
      expect(titles()).toEqual(
        routes.map((r) => r.title).sort((a, b) => b.localeCompare(a, 'ru')),
      ),
    )
    expect(screen.getByTestId('search')).toHaveTextContent('?sort=title-desc')
  })

  it('filters by theme and syncs the theme id to the URL', async () => {
    const user = userEvent.setup()
    const requests = renderCatalog()
    await screen.findByRole('list', { name: 'Маршруты' })
    await screen.findByRole('option', { name: themes[2].name })

    await user.selectOptions(screen.getByLabelText('Тема'), '3')

    await waitFor(() => expect(titles()).toEqual([routes[2].title]))
    expect(requests.at(-1)).toBe('?cityId=1&themeId=3&sort=id')
    expect(screen.getByTestId('search')).toHaveTextContent('?theme=3')
  })

  it('debounces search, sends it to the API and syncs it to the URL', async () => {
    const user = userEvent.setup()
    const requests = renderCatalog()
    await screen.findByRole('list', { name: 'Маршруты' })
    const before = requests.length

    await user.type(screen.getByLabelText('Поиск маршрута'), 'собор')

    await waitFor(() => expect(titles()).toEqual([routes[0].title]))
    // Typing five characters produced one request, not five.
    expect(requests.length - before).toBe(1)
    expect(requests.at(-1)).toContain(`search=${encodeURIComponent('собор')}`)
    expect(screen.getByTestId('search')).toHaveTextContent(
      `q=${encodeURIComponent('собор')}`,
    )
  })

  it('restores filters from the URL', async () => {
    const requests = renderCatalog(
      `/routes?q=${encodeURIComponent('архитект')}&theme=2&sort=title`,
    )
    await screen.findByRole('list', { name: 'Маршруты' })

    expect(screen.getByLabelText('Поиск маршрута')).toHaveValue('архитект')
    expect(screen.getByLabelText('Сортировка')).toHaveValue('title')
    expect(requests.at(-1)).toBe(
      `?cityId=1&themeId=2&search=${encodeURIComponent('архитект')}&sort=title`,
    )
  })

  it('shows a search-empty state when nothing matches', async () => {
    renderCatalog('/routes?q=zzzz')

    expect(
      await screen.findByText('По вашему запросу маршруты не найдены.'),
    ).toBeInTheDocument()
  })

  it('shows a Russian validation message for a 400 Problem Details response', async () => {
    server.use(
      http.get('*/api/routes', () =>
        HttpResponse.json(
          {
            title: 'One or more validation errors occurred.',
            status: 400,
            message: 'One or more validation errors occurred.',
            errors: { Sort: ['Sort must be id, title or title-desc.'] },
          },
          { status: 400 },
        ),
      ),
    )

    renderCatalog()

    expect(
      await screen.findByText('Проверьте введённые данные.'),
    ).toBeInTheDocument()
    expect(
      screen.getByText('Выбран неподдерживаемый порядок сортировки.'),
    ).toBeInTheDocument()
    expect(screen.queryByText(/Sort must be/)).not.toBeInTheDocument()
  })

  it('shows a retryable error when the server fails', async () => {
    server.use(
      http.get('*/api/routes', () => new HttpResponse(null, { status: 500 })),
    )

    renderCatalog()

    expect(
      await screen.findByText('На сервере произошла ошибка. Попробуйте позже.'),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: 'Повторить' }),
    ).toBeInTheDocument()
  })

  it('filters to favorites, mirrors it in the URL and toggles favorites from cards', async () => {
    const user = userEvent.setup()
    useFavoritesStore.setState({ routeIds: [routes[1].id] })
    renderCatalog()
    await screen.findByRole('list', { name: 'Маршруты' })

    await user.click(screen.getByRole('checkbox', { name: 'Только избранное' }))

    await waitFor(() => expect(titles()).toEqual([routes[1].title]))
    expect(screen.getByTestId('search')).toHaveTextContent('favorites=1')

    await user.click(
      screen.getByRole('button', {
        name: `Убрать «${routes[1].title}» из избранного`,
      }),
    )
    expect(
      await screen.findByText('В этом городе пока нет избранных маршрутов.'),
    ).toBeInTheDocument()
  })

  it('opens with the favorites filter from the URL', async () => {
    useFavoritesStore.setState({ routeIds: [routes[0].id] })
    renderCatalog('/routes?favorites=1')

    await screen.findByRole('list', { name: 'Маршруты' })
    expect(titles()).toEqual([routes[0].title])
    expect(
      screen.getByRole('checkbox', { name: 'Только избранное' }),
    ).toBeChecked()
  })

  describe('distance and duration filters', () => {
    it('filters by distance, mirrors it in the URL and announces the count', async () => {
      const user = userEvent.setup()
      renderCatalog()
      await screen.findByRole('list', { name: 'Маршруты' })
      expect(screen.getByText('Найдено 3 маршрута')).toBeInTheDocument()

      await user.selectOptions(screen.getByLabelText('Расстояние'), '2-4')

      await waitFor(() => expect(titles()).toEqual([routes[1].title]))
      expect(screen.getByTestId('search')).toHaveTextContent('?distance=2-4')
      expect(screen.getByText('Найден 1 маршрут')).toBeInTheDocument()
    })

    it('combines distance, duration and theme; routes without values only match "any"', async () => {
      const user = userEvent.setup()
      renderCatalog('/routes?distance=0-2&duration=0-45')

      expect(
        await screen.findByText(/Ничего не найдено|не найден/i),
      ).toBeInTheDocument()

      await user.selectOptions(screen.getByLabelText('Расстояние'), '')
      await user.selectOptions(screen.getByLabelText('Длительность'), '90-')
      await waitFor(() => expect(titles()).toEqual([routes[2].title]))

      await user.selectOptions(screen.getByLabelText('Расстояние'), '4-6')
      await waitFor(() => expect(titles()).toEqual([routes[2].title]))
      await user.selectOptions(screen.getByLabelText('Расстояние'), '2-4')
      await waitFor(() =>
        expect(screen.queryByRole('list', { name: 'Маршруты' })).toBeNull(),
      )
    })

    it('ignores unknown URL values and resets every filter', async () => {
      const user = userEvent.setup()
      renderCatalog('/routes?distance=zzz&duration=45-90&q=')
      await waitFor(() => expect(titles()).toEqual([routes[1].title]))
      expect(screen.getByLabelText('Расстояние')).toHaveValue('')

      await user.click(screen.getByRole('button', { name: 'Сбросить фильтры' }))

      await waitFor(() => expect(titles()).toHaveLength(3))
      expect(screen.getByTestId('search')).toHaveTextContent(/^$/)
      expect(screen.getByLabelText('Поиск маршрута')).toHaveFocus()
      expect(
        screen.queryByRole('button', { name: 'Сбросить фильтры' }),
      ).toBeNull()
    })
  })
})
