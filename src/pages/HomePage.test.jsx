import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router-dom'
import { describe, expect, it } from 'vitest'

import { themes } from '../data/places'
import HomePage from './HomePage'

function renderHome() {
  return render(
    <MemoryRouter>
      <HomePage />
    </MemoryRouter>,
  )
}

describe('HomePage', () => {
  it('shows the first theme with its places in visiting order', () => {
    renderHome()
    const [first] = themes

    expect(
      screen.getByRole('heading', { level: 2, name: first.title }),
    ).toBeInTheDocument()
    expect(document.querySelector('.walking-pill')).toHaveTextContent(
      `${first.places.length} мест`,
    )

    const cards = within(document.querySelector('.places-grid')).getAllByRole(
      'heading',
      { level: 3 },
    )
    expect(cards.map((card) => card.textContent)).toEqual(
      first.places.map((place) => place.name),
    )
  })

  it('switches the displayed route when another theme is chosen', async () => {
    const user = userEvent.setup()
    renderHome()
    const second = themes[1]

    await user.click(
      screen.getByRole('button', { name: new RegExp(second.title) }),
    )

    expect(
      screen.getByRole('heading', { level: 2, name: second.title }),
    ).toBeInTheDocument()
    const grid = within(document.querySelector('.places-grid'))
    expect(grid.getAllByRole('heading', { level: 3 })[0]).toHaveTextContent(
      second.places[0].name,
    )
  })
})
