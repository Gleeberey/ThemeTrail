import { describe, expect, it } from 'vitest'

import { getCityNameForms, pluralizePlaces } from './cityNames'

describe('getCityNameForms', () => {
  it('returns the Russian cases of a known city', () => {
    expect(getCityNameForms('Prague')).toEqual({
      nominative: 'Прага',
      accusative: 'Прагу',
      instrumental: 'Прагой',
    })
  })

  it('falls back to the API name for an unknown city', () => {
    expect(getCityNameForms('Lisbon')).toEqual({
      nominative: 'Lisbon',
      accusative: 'Lisbon',
      instrumental: 'Lisbon',
    })
  })

  it('returns null without a name', () => {
    expect(getCityNameForms(undefined)).toBeNull()
  })
})

describe('pluralizePlaces', () => {
  it.each([
    [1, '1 место'],
    [2, '2 места'],
    [4, '4 места'],
    [5, '5 мест'],
    [11, '11 мест'],
    [12, '12 мест'],
    [21, '21 место'],
    [22, '22 места'],
    [0, '0 мест'],
  ])('%i → %s', (count, expected) => {
    expect(pluralizePlaces(count)).toBe(expected)
  })
})
