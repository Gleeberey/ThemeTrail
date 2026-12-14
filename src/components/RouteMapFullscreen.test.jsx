import { act, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import RouteMap from './RouteMap'

const places = [
  { id: 1, number: 1, name: 'A', latitude: 54.68, longitude: 25.28 },
  { id: 2, number: 2, name: 'B', latitude: 54.69, longitude: 25.29 },
]

function renderMap() {
  render(
    <RouteMap
      places={places}
      line={{ kind: 'none', positions: [] }}
      selectedId={null}
      onSelect={() => {}}
    />,
  )
  return {
    region: screen.getByRole('region', {
      name: 'Интерактивная карта маршрута',
    }),
    toggle: screen.getByRole('button', { name: 'Во весь экран' }),
  }
}

function setFullscreenElement(element) {
  Object.defineProperty(document, 'fullscreenElement', {
    value: element,
    configurable: true,
  })
  act(() => {
    document.dispatchEvent(new Event('fullscreenchange'))
  })
}

describe('RouteMap fullscreen toggle', () => {
  beforeEach(() => {
    vi.stubGlobal('matchMedia', () => ({
      matches: true,
      addEventListener: () => {},
      removeEventListener: () => {},
    }))
  })
  afterEach(() => {
    vi.unstubAllGlobals()
    delete Element.prototype.requestFullscreen
    delete document.exitFullscreen
    delete document.fullscreenElement
  })

  it('uses the Fullscreen API and keeps focus on the toggle', async () => {
    const user = userEvent.setup()
    Element.prototype.requestFullscreen = vi.fn().mockResolvedValue()
    document.exitFullscreen = vi.fn().mockResolvedValue()
    const { region, toggle } = renderMap()
    expect(toggle).toHaveAttribute('aria-pressed', 'false')

    await user.click(toggle)
    expect(Element.prototype.requestFullscreen).toHaveBeenCalled()
    setFullscreenElement(region)

    const exit = screen.getByRole('button', {
      name: 'Выйти из полноэкранного режима',
    })
    expect(exit).toHaveAttribute('aria-pressed', 'true')
    expect(exit).toHaveFocus()

    await user.click(exit)
    expect(document.exitFullscreen).toHaveBeenCalled()
    setFullscreenElement(null)
    expect(screen.getByRole('button', { name: 'Во весь экран' })).toHaveFocus()
  })

  it('falls back to the expanded mode without the Fullscreen API; Escape leaves it', async () => {
    const user = userEvent.setup()
    const { region, toggle } = renderMap()

    await user.click(toggle)
    expect(region).toHaveClass('is-expanded')
    expect(
      screen.getByRole('button', { name: 'Выйти из полноэкранного режима' }),
    ).toHaveAttribute('aria-pressed', 'true')

    await user.keyboard('{Escape}')
    expect(region).not.toHaveClass('is-expanded')
    expect(screen.getByRole('button', { name: 'Во весь экран' })).toHaveFocus()

    await user.click(screen.getByRole('button', { name: 'Во весь экран' }))
    await user.click(
      screen.getByRole('button', { name: 'Выйти из полноэкранного режима' }),
    )
    expect(region).not.toHaveClass('is-expanded')
  })

  it('uses the expanded mode when the request is refused', async () => {
    const user = userEvent.setup()
    Element.prototype.requestFullscreen = vi
      .fn()
      .mockRejectedValue(new TypeError('denied'))
    const { region, toggle } = renderMap()

    await user.click(toggle)

    await vi.waitFor(() => expect(region).toHaveClass('is-expanded'))
  })
})
