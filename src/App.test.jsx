import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router-dom'
import { describe, expect, it, vi } from 'vitest'

import App from './App'

// Leaflet needs real layout; the map itself is covered by Playwright.
vi.mock('./components/RouteMap', () => ({
  default: () => <div role="region" aria-label="Карта (заглушка)" />,
}))

function renderAt(path) {
  return render(
    <MemoryRouter initialEntries={[path]}>
      <App />
    </MemoryRouter>,
  )
}

describe('App routing', () => {
  it('renders the home page at /', async () => {
    renderAt('/')

    expect(
      await screen.findByRole('heading', {
        level: 1,
        name: /Откройте Вильнюс/,
      }),
    ).toBeInTheDocument()
  })

  it('has a skip link as the first focusable element that focuses the main content', async () => {
    const user = userEvent.setup()
    renderAt('/about')

    await user.tab()
    const skip = screen.getByRole('link', {
      name: 'Перейти к основному содержимому',
    })
    expect(skip).toHaveFocus()

    await user.keyboard('{Enter}')
    expect(document.getElementById('main')).toHaveFocus()
  })

  it('renders the about page at /about', () => {
    renderAt('/about')

    expect(
      screen.getByRole('heading', { level: 1, name: 'About ThemeTrail' }),
    ).toBeInTheDocument()
  })

  it('renders the catalogue at /routes and a route page at /routes/:id', async () => {
    renderAt('/routes/1')

    expect(
      await screen.findByRole('heading', {
        level: 1,
        name: 'Исторический Вильнюс',
      }),
    ).toBeInTheDocument()
  })

  it('moves focus to the main content after client-side navigation but not on first render', async () => {
    const scrollTo = vi.spyOn(window, 'scrollTo').mockImplementation(() => {})
    const user = userEvent.setup()
    renderAt('/')

    expect(document.getElementById('main')).not.toHaveFocus()
    expect(scrollTo).not.toHaveBeenCalled()

    const catalogueLink = screen
      .getAllByRole('link')
      .find((link) => link.getAttribute('href') === '/routes')
    await user.click(catalogueLink)

    expect(await screen.findByRole('list', { name: 'Маршруты' })).toBeVisible()
    expect(document.getElementById('main')).toHaveFocus()
    expect(scrollTo).toHaveBeenCalledWith(0, 0)
  })
})
