import { act, renderHook, waitFor } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'

import { ApiError } from '../services/apiClient'
import { useApiQuery } from './useApiQuery'

describe('useApiQuery', () => {
  it('starts loading and then exposes the data', async () => {
    const fetcher = vi.fn().mockResolvedValue(['a'])

    const { result } = renderHook(() => useApiQuery('k', fetcher))

    expect(result.current.isLoading).toBe(true)
    await waitFor(() => expect(result.current.isLoading).toBe(false))
    expect(result.current.data).toEqual(['a'])
    expect(result.current.error).toBeNull()
  })

  it('exposes the error and retries via reload', async () => {
    const failure = new ApiError('boom', 500)
    const fetcher = vi
      .fn()
      .mockRejectedValueOnce(failure)
      .mockResolvedValueOnce('ok')

    const { result } = renderHook(() => useApiQuery('k', fetcher))

    await waitFor(() => expect(result.current.error).toBe(failure))
    expect(result.current.data).toBeNull()

    act(() => result.current.reload())

    await waitFor(() => expect(result.current.data).toBe('ok'))
    expect(result.current.error).toBeNull()
    expect(fetcher).toHaveBeenCalledTimes(2)
  })

  it('aborts the stale request when the key changes and ignores its result', async () => {
    const signals = []
    const resolvers = []
    const fetcher = vi.fn(
      (signal) =>
        new Promise((resolve) => {
          signals.push(signal)
          resolvers.push(resolve)
        }),
    )

    const { result, rerender } = renderHook(
      ({ key }) => useApiQuery(key, fetcher),
      { initialProps: { key: 'one' } },
    )

    rerender({ key: 'two' })

    expect(signals[0].aborted).toBe(true)
    expect(signals[1].aborted).toBe(false)

    await act(async () => resolvers[1]('fresh'))
    expect(result.current.data).toBe('fresh')

    // A fetcher can resolve after cancellation, even after the new data arrived.
    await act(async () => resolvers[0]('stale'))
    expect(result.current.data).toBe('fresh')
    expect(result.current.isLoading).toBe(false)
  })

  it('aborts the request on unmount without reporting an error', async () => {
    let signal
    const fetcher = vi.fn((s) => {
      signal = s
      return new Promise((_, reject) =>
        s.addEventListener('abort', () =>
          reject(new DOMException('aborted', 'AbortError')),
        ),
      )
    })

    const { unmount } = renderHook(() => useApiQuery('k', fetcher))
    unmount()

    expect(signal.aborted).toBe(true)
  })
})
