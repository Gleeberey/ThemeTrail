import { act, render, screen } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { describe, expect, it } from 'vitest'

import { useFavoritesStore } from '../store/favoritesStore'
import Header from './Header'

describe('Header favorites link', () => {
  it('links to /favorites and shows a count badge only when not empty', () => {
    render(
      <MemoryRouter>
        <Header />
      </MemoryRouter>,
    )

    const link = screen.getByRole('link', { name: 'Избранное' })
    expect(link).toHaveAttribute('href', '/favorites')
    expect(link).not.toHaveTextContent(/\d/)

    act(() => {
      useFavoritesStore.getState().add(1)
      useFavoritesStore.getState().add(2)
    })

    expect(screen.getByRole('link', { name: 'Избранное 2' })).toHaveTextContent(
      '2',
    )
  })

  it('links to the route builder', () => {
    render(
      <MemoryRouter>
        <Header />
      </MemoryRouter>,
    )

    expect(screen.getByRole('link', { name: 'Конструктор' })).toHaveAttribute(
      'href',
      '/builder',
    )
  })
})
