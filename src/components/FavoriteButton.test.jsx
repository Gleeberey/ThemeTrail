import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'

import { useFavoritesStore } from '../store/favoritesStore'
import FavoriteButton from './FavoriteButton'

describe('FavoriteButton', () => {
  it('toggles the favorite, label, pressed state and announces it', async () => {
    const user = userEvent.setup()
    render(<FavoriteButton routeId={1} title="Старый город" />)

    const add = screen.getByRole('button', {
      name: 'Добавить «Старый город» в избранное',
    })
    expect(add).toHaveAttribute('aria-pressed', 'false')

    await user.click(add)

    const remove = screen.getByRole('button', {
      name: 'Убрать «Старый город» из избранного',
    })
    expect(remove).toHaveAttribute('aria-pressed', 'true')
    expect(useFavoritesStore.getState().routeIds).toEqual([1])
    expect(screen.getByRole('status')).toHaveTextContent(
      '«Старый город» добавлен в избранное',
    )

    await user.click(remove)
    expect(useFavoritesStore.getState().routeIds).toEqual([])
    expect(screen.getByRole('status')).toHaveTextContent(
      '«Старый город» убран из избранного',
    )
  })

  it('is reachable and operable with the keyboard', async () => {
    const user = userEvent.setup()
    render(<FavoriteButton routeId={2} title="Route" />)

    await user.tab()
    expect(screen.getByRole('button')).toHaveFocus()
    await user.keyboard('{Enter}')
    expect(useFavoritesStore.getState().isFavorite(2)).toBe(true)
  })
})
