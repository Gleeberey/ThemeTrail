// @vitest-environment jsdom
import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, render, screen } from '@testing-library/react'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import RoutePage from './RoutePage'

vi.mock('../components/Header', () => ({
  default: () => null,
}))

vi.mock('../components/Footer', () => ({
  default: () => null,
}))

vi.mock('../components/PlaceCard', () => ({
  default: () => null,
}))

function renderRoutePage() {
  render(
    <MemoryRouter initialEntries={['/routes/0']}>
      <Routes>
        <Route path="/routes/:themeId" element={<RoutePage />} />
      </Routes>
    </MemoryRouter>,
  )
}

afterEach(() => {
  cleanup()
  vi.unstubAllGlobals()
})

describe('RoutePage API handling', () => {
  it.each([
    [401, 'Не удалось загрузить маршрут: требуется авторизация.'],
    [403, 'У вас нет доступа к этому маршруту.'],
    [404, 'Маршрут не найден.'],
    [500, 'На сервере произошла ошибка. Попробуйте позже.'],
  ])('handles HTTP status %i correctly', async (status, message) => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockResolvedValue({
        ok: false,
        status,
        json: async () => ({ message: 'Request failed' }),
      }),
    )

    renderRoutePage()

    expect(await screen.findByText(message)).toBeTruthy()
  })

  it('handles network errors', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockRejectedValue(new Error('Network error')),
    )

    renderRoutePage()

    expect(
      await screen.findByText(
        'Не удалось подключиться к серверу. Проверьте соединение.',
      ),
    ).toBeTruthy()
  })

  it('displays route data after a successful response', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn().mockResolvedValue({
        ok: true,
        status: 200,
        json: async () => ({
          id: 'history',
          title: 'Исторический Вильнюс',
          intro: 'Описание маршрута',
          places: [],
        }),
      }),
    )

    renderRoutePage()

    expect(
      await screen.findByText('Исторический Вильнюс'),
    ).toBeTruthy()
  })
})