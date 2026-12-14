import { describe, expect, it } from 'vitest'

import { detectLanguage, normalizeLanguage } from './languages'

describe('normalizeLanguage', () => {
  it.each([
    ['en', 'en'],
    ['EN-us', 'en'],
    [' pl ', 'pl'],
    ['lt-LT', 'lt'],
    ['ja', null],
    ['', null],
    [null, null],
    [undefined, null],
  ])('%j → %j', (value, expected) => {
    expect(normalizeLanguage(value)).toBe(expected)
  })
})

describe('detectLanguage', () => {
  it('prefers the stored choice', () => {
    expect(detectLanguage({ stored: 'de', browser: ['fr-FR'] })).toBe('de')
  })

  it('ignores an unsupported stored value and uses the first supported browser language', () => {
    expect(
      detectLanguage({ stored: 'xx', browser: ['ja', 'es-MX', 'fr'] }),
    ).toBe('es')
  })

  it('falls back to Russian', () => {
    expect(detectLanguage({ browser: ['ja'] })).toBe('ru')
    expect(detectLanguage()).toBe('ru')
  })
})
