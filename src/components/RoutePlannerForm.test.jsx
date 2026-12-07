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
import { afterEach, beforeEach, describe, expect, test } from 'vitest'

import RoutePlannerForm from './RoutePlannerForm'
import { routes } from '../mocks/fixtures'
import { server } from '../mocks/server'
import { useRoutePreferencesStore } from '../store/routePreferencesStore'

function renderForm() {
  return render(
    <MemoryRouter>
      <RoutePlannerForm />
    </MemoryRouter>,
  )
}

async function fillAndSubmit(user, startPoint = 'Hotel Vilnia') {
  await user.type(screen.getByLabelText(/Стартовая точка/i), startPoint)
  await submitForm(user)
}

async function submitForm(user) {
  const submit = screen.getByRole('button', { name: /Применить параметры/i })
  await waitFor(() => expect(submit).toBeEnabled())
  await user.click(submit)
}

/** Captures bodies of POST /api/routes/recommendations (handler passes through to the default). */
function captureRecommendationBodies() {
  const bodies = []
  server.events.on('request:start', async ({ request }) => {
    if (new URL(request.url).pathname === '/api/routes/recommendations') {
      bodies.push(await request.clone().json())
    }
  })
  return bodies
}

beforeEach(() => {
  useRoutePreferencesStore.setState({
    cityId: 1,
    cities: [{ id: 1, name: 'Vilnius', countryCode: 'LT' }],
    citiesStatus: 'loaded',
    selectedThemeSlug: 'history',
    duration: 120,
    startPoint: '',
  })
})

afterEach(() => {
  cleanup()
})

describe('RoutePlannerForm', () => {
  test('shows validation error and sends no request when start point is empty', async () => {
    const user = userEvent.setup()
    const bodies = captureRecommendationBodies()

    renderForm()

    await submitForm(user)

    expect(
      screen.getByText('Укажите стартовую точку маршрута.'),
    ).toBeInTheDocument()
    expect(bodies).toEqual([])
  })

  test('saves valid route parameters and shows recommendations', async () => {
    const user = userEvent.setup()
    const bodies = captureRecommendationBodies()

    renderForm()

    await user.type(screen.getByLabelText(/Стартовая точка/i), 'Hotel Vilnia')
    await user.selectOptions(screen.getByLabelText(/Продолжительность/i), '90')
    await submitForm(user)

    expect(screen.getByText(/Параметры сохранены/i)).toBeInTheDocument()
    expect(screen.getByText(/Hotel Vilnia/i)).toBeInTheDocument()
    expect(screen.getByText(/90 минут/i)).toBeInTheDocument()

    const state = useRoutePreferencesStore.getState()
    expect(state.startPoint).toBe('Hotel Vilnia')
    expect(state.duration).toBe(90)

    const list = await screen.findByRole('list', { name: 'Рекомендации' })
    const link = within(list).getByRole('link')
    expect(link).toHaveTextContent(`1. ${routes[0].title}`)
    expect(link).toHaveAttribute('href', `/routes/${routes[0].id}`)

    expect(bodies).toEqual([{ cityId: 1, preferredThemeIds: [1], limit: 5 }])
  })

  test('puts the selected theme first and appends ticked extra themes', async () => {
    const user = userEvent.setup()
    useRoutePreferencesStore.setState({ selectedThemeSlug: 'architecture' })
    const bodies = captureRecommendationBodies()

    renderForm()

    await user.click(
      await screen.findByRole('checkbox', { name: routes[0].title }),
    )
    await fillAndSubmit(user)

    const items = within(
      await screen.findByRole('list', { name: 'Рекомендации' }),
    ).getAllByRole('listitem')

    expect(bodies[0].preferredThemeIds).toEqual([2, 1])
    expect(items[0]).toHaveTextContent(`1. ${routes[1].title}`)
    expect(items[1]).toHaveTextContent(`2. ${routes[0].title}`)
  })

  test('shows an empty state when nothing matches', async () => {
    const user = userEvent.setup()
    server.use(
      http.post('*/api/routes/recommendations', () => HttpResponse.json([])),
    )

    renderForm()
    await fillAndSubmit(user)

    expect(
      await screen.findByText(/Подходящих маршрутов не найдено/),
    ).toBeInTheDocument()
  })

  test('shows a loading state while the request is in flight', async () => {
    const user = userEvent.setup()
    let release
    server.use(
      http.post('*/api/routes/recommendations', async () => {
        await new Promise((resolve) => {
          release = resolve
        })
        return HttpResponse.json([])
      }),
    )

    renderForm()
    await fillAndSubmit(user)

    expect(await screen.findByText('Подбираем маршруты...')).toBeInTheDocument()
    expect(
      screen.getByRole('button', { name: /Применить параметры/i }),
    ).toBeDisabled()

    release()
    expect(
      await screen.findByText(/Подходящих маршрутов не найдено/),
    ).toBeInTheDocument()
  })

  test('translates a 400 Problem Details response into Russian messages', async () => {
    const user = userEvent.setup()
    server.use(
      http.post('*/api/routes/recommendations', () =>
        HttpResponse.json(
          {
            title: 'One or more validation errors occurred.',
            status: 400,
            message: 'One or more validation errors occurred.',
            errors: {
              PreferredThemeIds: [
                "The field PreferredThemeIds must be a string or array type with a minimum length of '1'.",
              ],
            },
          },
          { status: 400 },
        ),
      ),
    )

    renderForm()
    await fillAndSubmit(user)

    const alert = await screen.findByRole('alert')
    expect(alert).toHaveTextContent('Проверьте введённые данные.')
    expect(alert).toHaveTextContent(
      'Выберите от 1 до 10 разных тем для рекомендаций.',
    )
    expect(alert).not.toHaveTextContent('must be a string')
  })

  test('shows a retryable error for a server failure and recovers on retry', async () => {
    const user = userEvent.setup()
    server.use(
      http.post(
        '*/api/routes/recommendations',
        () => new HttpResponse(null, { status: 500 }),
        { once: true },
      ),
    )

    renderForm()
    await fillAndSubmit(user)

    expect(
      await screen.findByText('На сервере произошла ошибка. Попробуйте позже.'),
    ).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Повторить' }))

    expect(
      await screen.findByRole('list', { name: 'Рекомендации' }),
    ).toBeInTheDocument()
    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
  })

  test('shows a connection error when the network is down', async () => {
    const user = userEvent.setup()
    server.use(
      http.post('*/api/routes/recommendations', () => HttpResponse.error()),
    )

    renderForm()
    await fillAndSubmit(user)

    expect(
      await screen.findByText(
        'Не удалось подключиться к серверу. Проверьте соединение.',
      ),
    ).toBeInTheDocument()
  })
})
