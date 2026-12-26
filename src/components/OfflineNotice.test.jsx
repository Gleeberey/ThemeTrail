import { act, render, screen } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'

import OfflineNotice from './OfflineNotice'

function goOffline(offline) {
  vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(!offline)
  act(() => {
    window.dispatchEvent(new Event(offline ? 'offline' : 'online'))
  })
}

describe('OfflineNotice', () => {
  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('shows nothing while online', () => {
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true)
    render(<OfflineNotice />)

    expect(screen.queryByRole('status')).not.toBeInTheDocument()
  })

  it('appears when the connection is lost and hides when it returns', () => {
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true)
    render(<OfflineNotice />)

    goOffline(true)
    expect(screen.getByRole('status')).toHaveTextContent(
      /Нет подключения к интернету/,
    )

    goOffline(false)
    expect(screen.queryByRole('status')).not.toBeInTheDocument()
  })

  it('is shown at once when the page opens offline', () => {
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(false)
    render(<OfflineNotice />)

    expect(screen.getByRole('status')).toHaveTextContent(
      /Открытые ранее страницы и маршруты доступны/,
    )
  })
})
