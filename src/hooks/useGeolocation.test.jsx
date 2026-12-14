import { act, renderHook } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'

import { useGeolocation } from './useGeolocation'

function mockGeolocation() {
  const getCurrentPosition = vi.fn()
  vi.stubGlobal('navigator', {
    ...navigator,
    geolocation: { getCurrentPosition },
  })
  return getCurrentPosition
}

const fix = {
  coords: { latitude: 54.68, longitude: 25.28, accuracy: 30 },
}

afterEach(() => {
  vi.unstubAllGlobals()
})

describe('useGeolocation', () => {
  it('does not request the position until locate() is called', () => {
    const getCurrentPosition = mockGeolocation()
    const { result } = renderHook(() => useGeolocation())
    expect(result.current.status).toBe('idle')
    expect(getCurrentPosition).not.toHaveBeenCalled()
  })

  it('locates with low accuracy options and exposes the position', () => {
    const getCurrentPosition = mockGeolocation()
    const { result } = renderHook(() => useGeolocation())

    act(() => result.current.locate())
    expect(result.current.status).toBe('locating')
    expect(getCurrentPosition.mock.calls[0][2]).toEqual({
      enableHighAccuracy: false,
      timeout: 10000,
      maximumAge: 60000,
    })

    act(() => getCurrentPosition.mock.calls[0][0](fix))
    expect(result.current.status).toBe('located')
    expect(result.current.position).toEqual({
      lat: 54.68,
      lon: 25.28,
      accuracy: 30,
    })
  })

  it.each([
    [1, 'denied'],
    [2, 'unavailable'],
    [3, 'timeout'],
    [99, 'unavailable'],
  ])('maps error code %i to %s', (code, status) => {
    const getCurrentPosition = mockGeolocation()
    const { result } = renderHook(() => useGeolocation())

    act(() => result.current.locate())
    act(() => getCurrentPosition.mock.calls[0][1]({ code }))
    expect(result.current.status).toBe(status)
    expect(result.current.position).toBeNull()
  })

  it('reports unsupported without navigator.geolocation', () => {
    vi.stubGlobal('navigator', { ...navigator, geolocation: undefined })
    const { result } = renderHook(() => useGeolocation())
    act(() => result.current.locate())
    expect(result.current.status).toBe('unsupported')
  })

  it('reports unsupported in an insecure context', () => {
    const getCurrentPosition = mockGeolocation()
    vi.stubGlobal('isSecureContext', false)
    const { result } = renderHook(() => useGeolocation())
    act(() => result.current.locate())
    expect(result.current.status).toBe('unsupported')
    expect(getCurrentPosition).not.toHaveBeenCalled()
  })

  it('clear() forgets the position and ignores a pending result', () => {
    const getCurrentPosition = mockGeolocation()
    const { result } = renderHook(() => useGeolocation())

    act(() => result.current.locate())
    act(() => getCurrentPosition.mock.calls[0][0](fix))
    act(() => result.current.clear())
    expect(result.current.status).toBe('idle')
    expect(result.current.position).toBeNull()

    act(() => result.current.locate())
    act(() => result.current.clear())
    act(() => getCurrentPosition.mock.calls[1][0](fix))
    expect(result.current.status).toBe('idle')
  })

  it('ignores results arriving after unmount', () => {
    const getCurrentPosition = mockGeolocation()
    const { result, unmount } = renderHook(() => useGeolocation())
    act(() => result.current.locate())
    unmount()
    expect(() => getCurrentPosition.mock.calls[0][0](fix)).not.toThrow()
  })
})
