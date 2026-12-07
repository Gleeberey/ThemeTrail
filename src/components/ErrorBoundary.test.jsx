import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'

import ErrorBoundary from './ErrorBoundary'

function Broken() {
  throw new Error('render failure')
}

describe('ErrorBoundary', () => {
  afterEach(() => {
    vi.restoreAllMocks()
    vi.unstubAllGlobals()
  })

  it('renders its children when nothing fails', () => {
    render(
      <ErrorBoundary>
        <p>Содержимое</p>
      </ErrorBoundary>,
    )

    expect(screen.getByText('Содержимое')).toBeInTheDocument()
  })

  it('replaces a crashed subtree with a fallback and logs the error', () => {
    const consoleError = vi.spyOn(console, 'error').mockImplementation(() => {})

    render(
      <ErrorBoundary>
        <Broken />
      </ErrorBoundary>,
    )

    expect(
      screen.getByRole('heading', { name: 'Что-то пошло не так' }),
    ).toBeInTheDocument()
    expect(consoleError).toHaveBeenCalledWith(
      'ThemeTrail application error:',
      expect.objectContaining({ message: 'render failure' }),
      expect.anything(),
    )
  })

  it('reloads the page from the fallback button', async () => {
    vi.spyOn(console, 'error').mockImplementation(() => {})
    const reload = vi.fn()
    vi.stubGlobal('location', { ...window.location, reload })
    const user = userEvent.setup()

    render(
      <ErrorBoundary>
        <Broken />
      </ErrorBoundary>,
    )
    await user.click(
      screen.getByRole('button', { name: 'Перезагрузить страницу' }),
    )

    expect(reload).toHaveBeenCalledOnce()
  })
})
