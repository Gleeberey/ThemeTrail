import { HttpResponse, http } from 'msw'
import { afterEach, describe, expect, it } from 'vitest'

import { problemDetails } from '../mocks/fixtures'
import { server } from '../mocks/server'
import {
  ApiError,
  apiRequest,
  buildQuery,
  isAbortError,
  setContentLanguage,
} from './apiClient'

describe('apiRequest', () => {
  it('returns parsed JSON and sends a JSON body with POST', async () => {
    let received
    server.use(
      http.post('*/api/echo', async ({ request }) => {
        received = {
          contentType: request.headers.get('content-type'),
          body: await request.json(),
        }
        return HttpResponse.json({ ok: true })
      }),
    )

    const result = await apiRequest('/api/echo', {
      method: 'POST',
      body: { cityId: 1 },
    })

    expect(result).toEqual({ ok: true })
    expect(received).toEqual({
      contentType: 'application/json',
      body: { cityId: 1 },
    })
  })

  it('parses Problem Details with validation errors into ApiError', async () => {
    server.use(
      http.get('*/api/fail', () =>
        HttpResponse.json(
          problemDetails(400, 'One or more validation errors occurred.', {
            Limit: ['The field Limit must be between 1 and 20.'],
          }),
          {
            status: 400,
            headers: { 'Content-Type': 'application/problem+json' },
          },
        ),
      ),
    )

    const error = await apiRequest('/api/fail').catch((e) => e)

    expect(error).toBeInstanceOf(ApiError)
    expect(error.status).toBe(400)
    expect(error.message).toBe('One or more validation errors occurred.')
    expect(error.errors).toEqual({
      Limit: ['The field Limit must be between 1 and 20.'],
    })
    expect(error.traceId).toBe('mock-trace-id')
    expect(error.correlationId).toBe('mock-correlation-id')
  })

  it('falls back to a default message when the error body is not JSON', async () => {
    server.use(
      http.get('*/api/broken', () => new HttpResponse('boom', { status: 502 })),
    )

    const error = await apiRequest('/api/broken').catch((e) => e)

    expect(error).toBeInstanceOf(ApiError)
    expect(error.status).toBe(502)
    expect(error.message).toBe('Request failed')
    expect(error.errors).toEqual({})
  })

  it('reports network failures with status 0', async () => {
    server.use(http.get('*/api/down', () => HttpResponse.error()))

    const error = await apiRequest('/api/down').catch((e) => e)

    expect(error).toBeInstanceOf(ApiError)
    expect(error.status).toBe(0)
  })

  it('rejects with AbortError when the signal is aborted', async () => {
    server.use(
      http.get('*/api/slow', async () => {
        await new Promise((resolve) => setTimeout(resolve, 200))
        return HttpResponse.json({})
      }),
    )
    const controller = new AbortController()

    const promise = apiRequest('/api/slow', { signal: controller.signal })
    controller.abort()

    const error = await promise.catch((e) => e)
    expect(isAbortError(error)).toBe(true)
  })

  it('ignores unknown extra fields in successful responses', async () => {
    server.use(
      http.get('*/api/extra', () =>
        HttpResponse.json({ id: 1, attribution: 'x', latitude: 54.68 }),
      ),
    )

    await expect(apiRequest('/api/extra')).resolves.toMatchObject({ id: 1 })
  })
})

describe('buildQuery', () => {
  it('skips empty values and encodes the rest', () => {
    expect(
      buildQuery({ cityId: 1, search: 'собор', sort: '', themeId: undefined }),
    ).toBe(`?cityId=1&search=${encodeURIComponent('собор')}`)
    expect(buildQuery({})).toBe('')
  })
})

describe('content language', () => {
  async function requestedUrl(path) {
    let url
    server.use(
      http.get('*/api/echo', ({ request }) => {
        url = new URL(request.url)
        return HttpResponse.json({})
      }),
    )
    await apiRequest(path)
    return url
  }

  afterEach(() => setContentLanguage('ru'))

  it('does not send lang for Russian', async () => {
    setContentLanguage('ru')
    expect((await requestedUrl('/api/echo')).searchParams.has('lang')).toBe(
      false,
    )
  })

  it('appends lang=en for English, with or without a query string', async () => {
    setContentLanguage('en')
    expect((await requestedUrl('/api/echo')).searchParams.get('lang')).toBe(
      'en',
    )

    const url = await requestedUrl('/api/echo?cityId=1')
    expect(url.searchParams.get('lang')).toBe('en')
    expect(url.searchParams.get('cityId')).toBe('1')
  })
})
