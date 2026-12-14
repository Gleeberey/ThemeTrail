import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, describe, expect, it, vi } from 'vitest'

import GpxButton from './GpxButton'

const places = [
  { name: 'Собор', latitude: 54.68, longitude: 25.28 },
  { name: 'Башня', latitude: 54.69, longitude: 25.29 },
]

afterEach(() => vi.restoreAllMocks())

describe('GpxButton', () => {
  it('downloads a GPX file with the stops, track and a slugified name', async () => {
    const user = userEvent.setup()
    let blob
    URL.createObjectURL = vi.fn((value) => {
      blob = value
      return 'blob:x'
    })
    URL.revokeObjectURL = vi.fn()
    let fileName
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(
      function () {
        fileName = this.download
      },
    )
    render(
      <GpxButton
        name="Historic Vilnius"
        mode="walking"
        description="Walking"
        places={places}
        track={[
          [54.68, 25.28],
          [54.69, 25.29],
        ]}
      />,
    )

    await user.click(screen.getByRole('button', { name: 'Скачать GPX' }))

    expect(fileName).toBe('historic-vilnius-walking.gpx')
    const text = await blob.text()
    expect(text).toContain('<name>Собор</name>')
    expect(text).toContain('<name>Башня</name>')
    expect(text.match(/<trkpt /g)).toHaveLength(2)
  })

  it('is disabled without places', () => {
    render(<GpxButton name="x" mode="walking" places={[]} />)
    expect(screen.getByRole('button', { name: 'Скачать GPX' })).toBeDisabled()
  })
})
