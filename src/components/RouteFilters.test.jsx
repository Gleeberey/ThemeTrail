// @vitest-environment jsdom

import '@testing-library/jest-dom/vitest'
import { cleanup, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, test, vi } from 'vitest'

import RouteFilters from './RouteFilters'

afterEach(() => {
  cleanup()
})

describe('RouteFilters', () => {
  test('updates search query', async () => {
    const user = userEvent.setup()
    const onSearchChange = vi.fn()

    render(
      <RouteFilters
        searchQuery=""
        onSearchChange={onSearchChange}
        sortOrder="id"
        onSortChange={vi.fn()}
      />,
    )

    const searchInput = screen.getByLabelText(/Поиск маршрута/i)

    await user.type(searchInput, 'архитектура')

    expect(onSearchChange).toHaveBeenCalled()
    expect(onSearchChange).toHaveBeenLastCalledWith('а')
  })

  test('changes sorting option', async () => {
    const user = userEvent.setup()
    const onSortChange = vi.fn()

    render(
      <RouteFilters
        searchQuery=""
        onSearchChange={vi.fn()}
        sortOrder="id"
        onSortChange={onSortChange}
      />,
    )

    const sortSelect = screen.getByLabelText(/Сортировка/i)

    await user.selectOptions(sortSelect, 'title-desc')

    expect(onSortChange).toHaveBeenCalledWith('title-desc')
  })

  test('offers exactly the sort values supported by the API', () => {
    render(
      <RouteFilters
        searchQuery=""
        onSearchChange={vi.fn()}
        sortOrder="id"
        onSortChange={vi.fn()}
      />,
    )

    const values = within(screen.getByLabelText(/Сортировка/i))
      .getAllByRole('option')
      .map((option) => option.value)

    expect(values).toEqual(['id', 'title', 'title-desc'])
    expect(screen.getByLabelText(/Сортировка/i)).toHaveValue('id')
  })
})
