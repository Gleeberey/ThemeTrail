import { describe, expect, it } from 'vitest'

import de from './de.json'
import en from './en.json'
import es from './es.json'
import fr from './fr.json'
import it_ from './it.json'
import lt from './lt.json'
import pl from './pl.json'
import ru from './ru.json'

const LOCALES = { en, lt, pl, de, it: it_, fr, es }

function flatten(object, prefix = '') {
  return Object.entries(object).flatMap(([key, value]) =>
    typeof value === 'object' && value !== null
      ? flatten(value, `${prefix}${key}.`)
      : [[`${prefix}${key}`, value]],
  )
}

const variables = (text) =>
  [...text.matchAll(/{{\s*(\w+)\s*}}/g)].map((m) => m[1]).sort()

const russian = Object.fromEntries(flatten(ru))

describe('locale files', () => {
  it('the Russian file has no empty values', () => {
    expect(Object.values(russian).filter((value) => !value.trim())).toEqual([])
  })

  describe.each(Object.entries(LOCALES))('%s', (code, locale) => {
    const strings = Object.fromEntries(flatten(locale))

    it('has exactly the keys of ru.json', () => {
      expect(Object.keys(strings).sort()).toEqual(Object.keys(russian).sort())
    })

    it('has no empty values', () => {
      expect(
        Object.entries(strings).filter(([, value]) => !String(value).trim()),
      ).toEqual([])
    })

    it('uses the same interpolation variables as ru.json', () => {
      for (const [key, value] of Object.entries(strings)) {
        expect(variables(value), `${code}:${key}`).toEqual(
          variables(russian[key]),
        )
      }
    })
  })
})
