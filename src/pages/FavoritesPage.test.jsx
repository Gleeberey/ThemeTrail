import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { HttpResponse, http } from 'msw'
import { MemoryRouter } from 'react-router-dom'
import { describe, expect, it } from 'vitest'

import i18n from '../i18n'
import { problemDetails, routes } from '../mocks/fixtures'
import { server } from '../mocks/server'
import { useFavoritesStore } from '../store/favoritesStore'
import FavoritesPage from './FavoritesPage'

function renderPage() {
  return render(
    <MemoryRouter initialEntries={['/favorites']}>
      <FavoritesPage />
    </MemoryRouter>,
  )
}

const favorite = (...ids) => useFavoritesStore.setState({ routeIds: ids })

describe('FavoritesPage', () => {
  it('shows an empty state with a link to the catalogue', () => {
    renderPage()

    expect(screen.getByText(/В избранном пока ничего нет/)).toBeInTheDocument()
    expect(
      screen.getByRole('link', { name: 'Перейти к маршрутам' }),
    ).toHaveAttribute('href', '/routes')
    expect(screen.queryByText('Очистить всё')).not.toBeInTheDocument()
  })

  it('lists routes in saved order and removes one', async () => {
    const user = userEvent.setup()
    favorite(2, 1)
    renderPage()

    const list = await screen.findByRole('list', {
      name: 'Избранные маршруты',
    })
    await waitFor(() =>
      expect(
        within(list)
          .getAllByRole('heading', { level: 2 })
          .map((h) => h.textContent),
      ).toEqual([routes[1].title, routes[0].title]),
    )

    await user.click(
      screen.getByRole('button', {
        name: `Убрать «${routes[1].title}» из избранного`,
      }),
    )

    expect(useFavoritesStore.getState().routeIds).toEqual([1])
    expect(screen.queryByText(routes[1].title)).not.toBeInTheDocument()
  })

  it('offers removal for a route that no longer exists', async () => {
    const user = userEvent.setup()
    favorite(9999)
    renderPage()

    expect(
      await screen.findByText('Этот маршрут больше недоступен'),
    ).toBeInTheDocument()
    await user.click(
      screen.getByRole('button', { name: 'Убрать из избранного' }),
    )
    expect(useFavoritesStore.getState().routeIds).toEqual([])
    expect(screen.getByText(/В избранном пока ничего нет/)).toBeInTheDocument()
  })

  it('retries after a server error', async () => {
    const user = userEvent.setup()
    favorite(1)
    server.use(
      http.get('*/api/routes/:id', () =>
        HttpResponse.json(problemDetails(500, 'boom'), { status: 500 }),
      ),
    )
    renderPage()

    await screen.findByRole('alert')
    server.resetHandlers()
    await user.click(screen.getByRole('button', { name: 'Повторить' }))
    expect(await screen.findByText(routes[0].title)).toBeInTheDocument()
  })

  it('clears everything only after confirmation', async () => {
    const user = userEvent.setup()
    favorite(1, 2)
    renderPage()
    await screen.findByText(routes[0].title)

    await user.click(screen.getByRole('button', { name: 'Очистить всё' }))
    await user.click(screen.getByRole('button', { name: 'Отмена' }))
    expect(useFavoritesStore.getState().routeIds).toEqual([1, 2])

    await user.click(screen.getByRole('button', { name: 'Очистить всё' }))
    expect(screen.getByRole('alertdialog')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: 'Да, очистить' }))

    expect(useFavoritesStore.getState().routeIds).toEqual([])
    expect(screen.getByText(/В избранном пока ничего нет/)).toBeInTheDocument()
  })

  it('reloads the routes when the language changes', async () => {
    favorite(1)
    const languages = []
    server.events.on('request:start', ({ request }) => {
      if (new URL(request.url).pathname === '/api/routes/1') {
        languages.push(new URL(request.url).searchParams.get('lang'))
      }
    })
    renderPage()
    await screen.findByText(routes[0].title)

    await i18n.changeLanguage('en')

    expect(
      await screen.findByRole('heading', { name: 'Favorites' }),
    ).toBeInTheDocument()
    await waitFor(() => expect(languages).toHaveLength(2))
    expect(languages[1]).toBe('en')
  })
})
