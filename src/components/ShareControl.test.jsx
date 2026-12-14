import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'

import ShareControl from './ShareControl'

const URL_ = 'http://localhost/routes/1?mode=cycling'

function setNavigator(props) {
  for (const [key, value] of Object.entries(props)) {
    Object.defineProperty(navigator, key, { value, configurable: true })
  }
}

afterEach(() => {
  setNavigator({ share: undefined, clipboard: undefined })
})

describe('ShareControl', () => {
  it('uses navigator.share when available', async () => {
    const user = userEvent.setup()
    const share = vi.fn().mockResolvedValue()
    setNavigator({ share })
    render(<ShareControl url={URL_} title="Route" />)

    await user.click(screen.getByRole('button', { name: 'Поделиться' }))

    expect(share).toHaveBeenCalledWith({ title: 'Route', url: URL_ })
    expect(screen.queryByText('Ссылка скопирована.')).not.toBeInTheDocument()
  })

  it('does nothing more when the share sheet is dismissed', async () => {
    const user = userEvent.setup()
    const writeText = vi.fn()
    setNavigator({
      share: vi.fn().mockRejectedValue(new DOMException('', 'AbortError')),
      clipboard: { writeText },
    })
    render(<ShareControl url={URL_} title="Route" />)

    await user.click(screen.getByRole('button', { name: 'Поделиться' }))

    expect(writeText).not.toHaveBeenCalled()
  })

  it('copies the full URL and shows a status when there is no share API', async () => {
    const user = userEvent.setup()
    const writeText = vi.fn().mockResolvedValue()
    setNavigator({ clipboard: { writeText } })
    render(<ShareControl url={URL_} title="Route" />)

    await user.click(screen.getByRole('button', { name: 'Поделиться' }))

    expect(writeText).toHaveBeenCalledWith(URL_)
    expect(await screen.findByRole('status')).toHaveTextContent(
      'Ссылка скопирована.',
    )
  })

  it('falls back to copying when sharing fails', async () => {
    const user = userEvent.setup()
    const writeText = vi.fn().mockResolvedValue()
    setNavigator({
      share: vi.fn().mockRejectedValue(new Error('denied')),
      clipboard: { writeText },
    })
    render(<ShareControl url={URL_} title="Route" />)

    await user.click(screen.getByRole('button', { name: 'Поделиться' }))

    expect(writeText).toHaveBeenCalledWith(URL_)
  })

  it('shows a read-only field when the clipboard is unavailable', async () => {
    const user = userEvent.setup()
    setNavigator({ clipboard: undefined })
    render(<ShareControl url={URL_} title="Route" />)

    await user.click(screen.getByRole('button', { name: 'Поделиться' }))

    const field = await screen.findByLabelText(/Скопируйте ссылку вручную/)
    expect(field).toHaveAttribute('readonly')
    expect(field).toHaveValue(URL_)
  })

  it('ignores navigator.share when native sharing is off and reports to onStatus', async () => {
    const user = userEvent.setup()
    const share = vi.fn()
    const onStatus = vi.fn()
    setNavigator({
      share,
      clipboard: { writeText: vi.fn().mockResolvedValue() },
    })
    render(
      <ShareControl
        url={URL_}
        label="Копия"
        useNativeShare={false}
        onStatus={onStatus}
      />,
    )

    await user.click(screen.getByRole('button', { name: 'Копия' }))

    expect(share).not.toHaveBeenCalled()
    expect(onStatus).toHaveBeenCalledWith('Ссылка скопирована.')
  })
})
