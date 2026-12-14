import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { HttpResponse, http } from 'msw'
import { MemoryRouter, Route, Routes, useLocation } from 'react-router-dom'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { problemDetails, routes } from '../mocks/fixtures'
import { server } from '../mocks/server'
import {
  CUSTOM_ROUTES_KEY,
  useCustomRoutesStore,
} from '../store/customRoutesStore'
import { useRoutePreferencesStore } from '../store/routePreferencesStore'
import BuilderPage from './BuilderPage'

// Leaflet needs real layout: the map is a stub exposing its props contract.
vi.mock('../components/RouteMap', () => ({
  default: ({ places, line, footLinks = [] }) => (
    <div
      role="region"
      aria-label="Карта (заглушка)"
      data-line={line.kind}
      data-points={line.positions.length}
      data-foot-links={footLinks.length}
      data-places={places.map((p) => p.id).join(',')}
    />
  ),
}))

const vilnius = routes.filter((r) => r.cityId === 1).flatMap((r) => r.places)
const riga = routes.filter((r) => r.cityId === 2).flatMap((r) => r.places)
const name = (id) => [...vilnius, ...riga].find((p) => p.id === id).name

function Probe() {
  const location = useLocation()
  return <output data-testid="url">{location.search}</output>
}

function renderBuilder(path = '/builder') {
  return render(
    <MemoryRouter initialEntries={[path]}>
      <Probe />
      <Routes>
        <Route path="/builder" element={<BuilderPage />} />
      </Routes>
    </MemoryRouter>,
  )
}

const url = () => screen.getByTestId('url').textContent
const addButton = (id) =>
  screen.findByRole('button', { name: `Добавить «${name(id)}» в маршрут` })
const stopsList = () =>
  screen.getByRole('list', { name: 'Выбранные остановки' })
const stopNames = () =>
  within(stopsList())
    .getAllByRole('listitem')
    .map((li) => li.querySelector('strong').textContent)
const map = () => screen.getByRole('region', { name: 'Карта (заглушка)' })
const WAIT = { timeout: 4000 }

async function addPlaces(user, ...ids) {
  for (const id of ids) await user.click(await addButton(id))
}

const directionsProblem = (status, message) =>
  http.get('*/api/places/directions', () =>
    HttpResponse.json(problemDetails(status, message), {
      status,
      headers: { 'Content-Type': 'application/problem+json' },
    }),
  )

describe('BuilderPage', () => {
  afterEach(() => vi.restoreAllMocks())

  it('lists the places of the selected city and filters them by name', async () => {
    const user = userEvent.setup()
    renderBuilder()

    await addButton(1)
    expect(
      screen.getByText('Добавьте минимум 2 места', { exact: false }),
    ).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Рижский замок/ })).toBeNull()

    await user.type(screen.getByLabelText('Поиск места по названию'), 'башня')
    expect(screen.getByRole('button', { name: /Башня Гедимина/ })).toBeVisible()
    expect(screen.queryByRole('button', { name: /Кафедральный/ })).toBeNull()

    await user.clear(screen.getByLabelText('Поиск места по названию'))
    await user.type(screen.getByLabelText('Поиск места по названию'), 'zzz')
    expect(screen.getByText('Ничего не найдено.')).toBeInTheDocument()
  })

  it('adds, reorders and removes stops, announces changes and syncs the URL', async () => {
    const user = userEvent.setup()
    renderBuilder()

    await addPlaces(user, 1, 2, 3)
    expect(stopNames()).toEqual([name(1), name(2), name(3)])
    expect(url()).toBe('?places=1,2,3&mode=walking')
    expect(
      screen.getByText(`«${name(3)}» добавлено: остановка 3 из 3.`),
    ).toBeInTheDocument()
    expect(map()).toHaveAttribute('data-places', '1,2,3')

    await user.click(
      screen.getByRole('button', { name: `Поднять «${name(3)}» выше` }),
    )
    expect(stopNames()).toEqual([name(1), name(3), name(2)])
    expect(url()).toBe('?places=1,3,2&mode=walking')
    expect(
      screen.getByText(`«${name(3)}» перемещено на позицию 2 из 3.`),
    ).toBeInTheDocument()
    // Keyboard focus follows the moved item.
    expect(
      screen.getByRole('button', { name: `Поднять «${name(3)}» выше` }),
    ).toHaveFocus()

    await user.click(
      screen.getByRole('button', { name: `Опустить «${name(1)}» ниже` }),
    )
    expect(stopNames()).toEqual([name(3), name(1), name(2)])

    // The first stop cannot go up, the last cannot go down.
    const items = within(stopsList()).getAllByRole('listitem')
    expect(
      within(items[0]).getByRole('button', { name: /Поднять/ }),
    ).toBeDisabled()
    expect(
      within(items[2]).getByRole('button', { name: /Опустить/ }),
    ).toBeDisabled()

    await user.click(
      screen.getByRole('button', { name: `Убрать «${name(1)}» из маршрута` }),
    )
    expect(stopNames()).toEqual([name(3), name(2)])
    expect(url()).toBe('?places=3,2&mode=walking')
    expect(
      screen.getByText(`«${name(1)}» убрано из маршрута.`),
    ).toBeInTheDocument()

    await user.click(
      screen.getByRole('button', { name: `Убрать «${name(3)}» из маршрута` }),
    )
    await user.click(
      screen.getByRole('button', { name: `Убрать «${name(2)}» из маршрута` }),
    )
    expect(url()).toBe('')
    expect(
      screen.getByRole('button', { name: /Скопировать ссылку/ }),
    ).toBeDisabled()
  })

  it('does not add a place twice and stops at 12 stops', async () => {
    const user = userEvent.setup()
    renderBuilder()

    await addPlaces(user, 1)
    const added = await screen.findByRole('button', {
      name: `Добавлено: ${name(1)}`,
    })
    await user.click(added)
    expect(stopNames()).toHaveLength(1)
    expect(added).toHaveAttribute('aria-disabled', 'true')

    await addPlaces(user, ...vilnius.slice(1).map((p) => p.id))
    expect(stopNames()).toHaveLength(12)
    expect(
      screen.getByText('Можно добавить не больше 12 остановок.'),
    ).toBeInTheDocument()
  })

  it('shows the computed route, totals and legs', async () => {
    const user = userEvent.setup()
    renderBuilder()

    await addPlaces(user, 1)
    expect(
      screen.getByText('Добавьте ещё хотя бы одно место', { exact: false }),
    ).toBeInTheDocument()
    expect(map()).toHaveAttribute('data-line', 'none')

    await addPlaces(user, 2, 3)
    await waitFor(
      () => expect(map()).toHaveAttribute('data-line', 'path'),
      WAIT,
    )
    expect(map()).toHaveAttribute('data-points', '3')
    expect(screen.getByText(/^Всего: .+ м|^Всего: .+ км/)).toBeInTheDocument()
    expect(screen.getAllByText(/^До следующей остановки:/)).toHaveLength(2)
    expect(screen.getByText(/FOSSGIS \/ OSRM/)).toBeInTheDocument()
  })

  it('requests directions for the chosen mode once, after the debounce', async () => {
    const user = userEvent.setup()
    const requests = []
    server.use(
      http.get('*/api/places/directions', ({ request }) => {
        requests.push(new URL(request.url).search)
        return undefined
      }),
    )
    renderBuilder('/builder?places=1,2&mode=driving')

    await waitFor(
      () => expect(map()).toHaveAttribute('data-line', 'path'),
      WAIT,
    )
    expect(requests).toEqual(['?ids=1%2C2&mode=driving'])
    expect(screen.getByRole('radio', { name: 'Авто' })).toBeChecked()

    await user.click(screen.getByRole('radio', { name: 'Велосипед' }))
    expect(url()).toBe('?places=1,2&mode=cycling')
    await waitFor(() => expect(requests).toHaveLength(2), WAIT)
    expect(requests[1]).toBe('?ids=1%2C2&mode=cycling')
  })

  it('explains a missing route (404) without drawing a line', async () => {
    server.use(directionsProblem(404, 'No Route'))
    renderBuilder('/builder?places=1,2')

    expect(
      await screen.findByText(/между этими местами не найден/, {}, WAIT),
    ).toBeInTheDocument()
    expect(map()).toHaveAttribute('data-line', 'none')
    expect(screen.queryByRole('button', { name: 'Повторить' })).toBeNull()
  })

  it('explains places of different cities (422)', async () => {
    server.use(directionsProblem(422, 'different cities'))
    renderBuilder('/builder?places=1,2')

    expect(
      await screen.findByText(/находятся в разных городах/, {}, WAIT),
    ).toBeInTheDocument()
    expect(map()).toHaveAttribute('data-line', 'none')
  })

  it('reports a bad request (400)', async () => {
    server.use(directionsProblem(400, 'bad'))
    renderBuilder('/builder?places=1,2')

    expect(
      await screen.findByText(/проверьте выбранные места/, {}, WAIT),
    ).toBeInTheDocument()
  })

  it('shows an unavailable provider (503) and retries', async () => {
    const user = userEvent.setup()
    let calls = 0
    server.use(
      http.get('*/api/places/directions', () => {
        calls += 1
        return calls === 1
          ? HttpResponse.json(problemDetails(503, 'down'), { status: 503 })
          : undefined
      }),
    )
    renderBuilder('/builder?places=1,2')

    expect(
      await screen.findByText(
        /сервис маршрутизации временно недоступен/,
        {},
        WAIT,
      ),
    ).toBeInTheDocument()
    expect(map()).toHaveAttribute('data-line', 'none')

    await user.click(screen.getByRole('button', { name: 'Повторить' }))
    await waitFor(
      () => expect(map()).toHaveAttribute('data-line', 'path'),
      WAIT,
    )
  })

  it('shows an error with retry when the places cannot be loaded', async () => {
    const user = userEvent.setup()
    let fail = true
    server.use(
      http.get('*/api/places', () =>
        fail
          ? HttpResponse.json(problemDetails(500, 'boom'), { status: 500 })
          : undefined,
      ),
    )
    renderBuilder()

    const retry = await screen.findByRole('button', { name: 'Повторить' })
    fail = false
    await user.click(retry)
    await addButton(1)
  })

  it('opens a link, drops unknown ids with a notice and normalizes the URL', async () => {
    renderBuilder('/builder?places=1,99999,abc,2,2&mode=bogus')

    await waitFor(() => expect(stopNames()).toEqual([name(1), name(2)]))
    expect(
      screen.getByText(
        '1 место из ссылки недоступно в этом городе и было убрано.',
      ),
    ).toBeInTheDocument()
    await waitFor(() => expect(url()).toBe('?places=1,2&mode=walking'))
  })

  it('keeps the known ids when the first id is unknown everywhere', async () => {
    renderBuilder('/builder?places=99999,1')

    expect(
      await screen.findByText(/1 место из ссылки недоступно/),
    ).toBeInTheDocument()
    expect(stopNames()).toEqual([name(1)])
    await waitFor(() => expect(url()).toBe('?places=1&mode=walking'))
  })

  it('switches the header city when the ids belong to another city', async () => {
    renderBuilder('/builder?places=13,14&mode=cycling')

    await waitFor(() => expect(stopNames()).toEqual([name(13), name(14)]))
    expect(screen.getByLabelText('Город')).toHaveValue('2')
    expect(useRoutePreferencesStore.getState().cityId).toBe(2)
    await waitFor(() => expect(url()).toBe('?places=13,14&mode=cycling'))
    expect(screen.queryByText(/из ссылки недоступн/)).toBeNull()
  })

  it('starts a new route when the header city is changed', async () => {
    const user = userEvent.setup()
    renderBuilder('/builder?places=1,2')
    await waitFor(() => expect(stopNames()).toHaveLength(2))

    await user.selectOptions(screen.getByLabelText('Город'), '2')
    await addButton(13)
    expect(
      screen.queryByRole('list', { name: 'Выбранные остановки' }),
    ).toBeNull()
    expect(url()).toBe('')
  })

  it('validates the name, saves, renames, opens and deletes routes', async () => {
    const user = userEvent.setup()
    renderBuilder()
    await addPlaces(user, 1, 2, 3)

    const nameInput = screen.getByLabelText('Название маршрута')
    await user.click(screen.getByRole('button', { name: 'Сохранить маршрут' }))
    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Введите название от 1 до 80 символов.',
    )
    expect(nameInput).toHaveAttribute('aria-invalid', 'true')

    await user.type(nameInput, 'x'.repeat(81))
    await user.click(screen.getByRole('button', { name: 'Сохранить маршрут' }))
    expect(screen.getByRole('alert')).toBeInTheDocument()

    await user.clear(nameInput)
    await user.type(nameInput, '  Мой день  ')
    await user.click(screen.getByRole('button', { name: 'Сохранить маршрут' }))
    expect(screen.getByText('Маршрут «Мой день» сохранён.')).toBeInTheDocument()
    expect(nameInput).toHaveValue('')
    expect(
      JSON.parse(window.localStorage.getItem(CUSTOM_ROUTES_KEY)).routes[0],
    ).toMatchObject({ name: 'Мой день', cityId: 1, placeIds: [1, 2, 3] })

    // Rename (with validation).
    await user.click(
      screen.getByRole('button', { name: 'Переименовать маршрут «Мой день»' }),
    )
    const renameInput = screen.getByLabelText('Новое название для «Мой день»')
    await user.clear(renameInput)
    await user.click(screen.getByRole('button', { name: 'Сохранить' }))
    expect(
      screen.getByText('Введите название от 1 до 80 символов.'),
    ).toBeInTheDocument()
    await user.type(renameInput, 'Вечер')
    await user.click(screen.getByRole('button', { name: 'Сохранить' }))
    expect(
      screen.getByText('Маршрут переименован: «Вечер».'),
    ).toBeInTheDocument()
    expect(useCustomRoutesStore.getState().routes[0].name).toBe('Вечер')

    // Open it after clearing the current route.
    for (const id of [1, 2, 3]) {
      await user.click(
        screen.getByRole('button', {
          name: `Убрать «${name(id)}» из маршрута`,
        }),
      )
    }
    expect(url()).toBe('')
    await user.click(
      screen.getByRole('button', { name: 'Открыть маршрут «Вечер»' }),
    )
    await waitFor(() => expect(stopNames()).toHaveLength(3))
    expect(url()).toBe('?places=1,2,3&mode=walking')
    expect(screen.getByText('Маршрут «Вечер» открыт.')).toBeInTheDocument()

    // Delete needs a confirmation; cancel keeps the route.
    await user.click(
      screen.getByRole('button', { name: 'Удалить маршрут «Вечер»' }),
    )
    await user.click(screen.getByRole('button', { name: 'Отмена' }))
    expect(useCustomRoutesStore.getState().routes).toHaveLength(1)

    await user.click(
      screen.getByRole('button', { name: 'Удалить маршрут «Вечер»' }),
    )
    const dialog = screen.getByRole('alertdialog')
    await user.click(within(dialog).getByRole('button', { name: 'Удалить' }))
    expect(useCustomRoutesStore.getState().routes).toEqual([])
    expect(screen.getByText('Маршрут «Вечер» удалён.')).toBeInTheDocument()
    expect(
      screen.getByText('Сохранённых маршрутов пока нет.'),
    ).toBeInTheDocument()
  }, 20000)

  it('refuses to save fewer than two stops', async () => {
    const user = userEvent.setup()
    renderBuilder()
    await addPlaces(user, 1)

    await user.type(screen.getByLabelText('Название маршрута'), 'Один')
    await user.click(screen.getByRole('button', { name: 'Сохранить маршрут' }))
    expect(screen.getByRole('alert')).toHaveTextContent('минимум 2 остановки')
    expect(useCustomRoutesStore.getState().routes).toEqual([])
  })

  it('reports a full list of saved routes', async () => {
    const user = userEvent.setup()
    renderBuilder('/builder?places=1,2')
    await waitFor(() => expect(stopNames()).toHaveLength(2))
    for (let i = 0; i < 50; i += 1) {
      useCustomRoutesStore
        .getState()
        .add({ name: `R${i}`, cityId: 1, placeIds: [1, 2], mode: 'walking' })
    }

    await user.type(screen.getByLabelText('Название маршрута'), 'Ещё')
    await user.click(screen.getByRole('button', { name: 'Сохранить маршрут' }))
    expect(screen.getByRole('alert')).toHaveTextContent(
      'не больше 50 маршрутов',
    )
  })

  it('opens a saved route of another city and switches the city', async () => {
    const user = userEvent.setup()
    useCustomRoutesStore
      .getState()
      .add({ name: 'Рига', cityId: 2, placeIds: [13, 99999], mode: 'driving' })
    renderBuilder()
    await addButton(1)

    await user.click(
      screen.getByRole('button', { name: 'Открыть маршрут «Рига»' }),
    )
    await waitFor(() => expect(stopNames()).toEqual([name(13)]))
    expect(screen.getByLabelText('Город')).toHaveValue('2')
    expect(screen.getByRole('radio', { name: 'Авто' })).toBeChecked()
    await waitFor(() => expect(url()).toBe('?places=13&mode=driving'))
    expect(screen.getByText(/1 место из ссылки недоступно/)).toBeInTheDocument()
  })

  it('copies the link to the clipboard', async () => {
    const user = userEvent.setup()
    renderBuilder('/builder?places=1,2&mode=cycling')
    await waitFor(() => expect(stopNames()).toHaveLength(2))
    const writeText = vi.spyOn(navigator.clipboard, 'writeText')

    await user.click(screen.getByRole('button', { name: 'Скопировать ссылку' }))
    expect(writeText).toHaveBeenCalledWith(
      `${window.location.origin}/builder?places=1,2&mode=cycling`,
    )
    expect(await screen.findByText('Ссылка скопирована.')).toBeInTheDocument()
    expect(screen.queryByLabelText(/вручную/)).toBeNull()
  })

  it('shows the link in a read-only field when copying fails', async () => {
    const user = userEvent.setup()
    renderBuilder('/builder?places=1,2')
    await waitFor(() => expect(stopNames()).toHaveLength(2))
    vi.spyOn(navigator.clipboard, 'writeText').mockRejectedValue(
      new Error('denied'),
    )

    await user.click(screen.getByRole('button', { name: 'Скопировать ссылку' }))
    const field = await screen.findByLabelText(/Скопируйте ссылку вручную/)
    expect(field).toHaveAttribute('readonly')
    expect(field).toHaveValue(
      `${window.location.origin}/builder?places=1,2&mode=walking`,
    )
  })

  it('falls back when the clipboard API does not exist', async () => {
    const user = userEvent.setup()
    renderBuilder('/builder?places=1,2')
    await waitFor(() => expect(stopNames()).toHaveLength(2))
    Object.defineProperty(navigator, 'clipboard', {
      value: undefined,
      configurable: true,
    })

    await user.click(screen.getByRole('button', { name: 'Скопировать ссылку' }))
    expect(
      await screen.findByLabelText(/Скопируйте ссылку вручную/),
    ).toBeInTheDocument()
  })
})
