// Russian display names for the catalogue cities. The API returns English
// names; the interface is in Russian and needs the grammatical cases used on
// the home page ("Откройте Прагу", "познакомьтесь с Прагой").
const CITY_NAMES_RU = {
  Amsterdam: ['Амстердам', 'Амстердам', 'Амстердамом'],
  Athens: ['Афины', 'Афины', 'Афинами'],
  Barcelona: ['Барселона', 'Барселону', 'Барселоной'],
  Berlin: ['Берлин', 'Берлин', 'Берлином'],
  Białystok: ['Белосток', 'Белосток', 'Белостоком'],
  Brussels: ['Брюссель', 'Брюссель', 'Брюсселем'],
  Budapest: ['Будапешт', 'Будапешт', 'Будапештом'],
  Copenhagen: ['Копенгаген', 'Копенгаген', 'Копенгагеном'],
  Florence: ['Флоренция', 'Флоренцию', 'Флоренцией'],
  Hamburg: ['Гамбург', 'Гамбург', 'Гамбургом'],
  Helsinki: ['Хельсинки', 'Хельсинки', 'Хельсинки'],
  Kraków: ['Краков', 'Краков', 'Краковом'],
  Lisbon: ['Лиссабон', 'Лиссабон', 'Лиссабоном'],
  Madrid: ['Мадрид', 'Мадрид', 'Мадридом'],
  Milan: ['Милан', 'Милан', 'Миланом'],
  Munich: ['Мюнхен', 'Мюнхен', 'Мюнхеном'],
  Oslo: ['Осло', 'Осло', 'Осло'],
  Paris: ['Париж', 'Париж', 'Парижем'],
  Porto: ['Порту', 'Порту', 'Порту'],
  Prague: ['Прага', 'Прагу', 'Прагой'],
  Riga: ['Рига', 'Ригу', 'Ригой'],
  Rome: ['Рим', 'Рим', 'Римом'],
  Sanremo: ['Сан-Ремо', 'Сан-Ремо', 'Сан-Ремо'],
  Stockholm: ['Стокгольм', 'Стокгольм', 'Стокгольмом'],
  Tallinn: ['Таллин', 'Таллин', 'Таллином'],
  Venice: ['Венеция', 'Венецию', 'Венецией'],
  Vienna: ['Вена', 'Вену', 'Веной'],
  Vilnius: ['Вильнюс', 'Вильнюс', 'Вильнюсом'],
  Warsaw: ['Варшава', 'Варшаву', 'Варшавой'],
  Zurich: ['Цюрих', 'Цюрих', 'Цюрихом'],
}

/**
 * @param {string | null | undefined} name City name as returned by the API.
 * @param {string | null | undefined} [nameRu] Russian name from the API, used
 *   unchanged in every case for a city that has no declension table entry.
 * @returns {{ nominative: string, accusative: string, instrumental: string } | null}
 *   Russian forms; otherwise the Russian or the API name unchanged.
 */
export function getCityNameForms(name, nameRu) {
  if (!name) return null

  const fallback = nameRu || name
  const [nominative, accusative, instrumental] = CITY_NAMES_RU[name] ?? [
    fallback,
    fallback,
    fallback,
  ]

  return { nominative, accusative, instrumental }
}

/**
 * Forms of a city name for the interface language. Russian keeps its
 * grammatical cases; other languages use the localized name of the API
 * (`displayName`, falling back to `name`) in every form, because their
 * sentences are phrased so that no case is needed.
 *
 * @param {{ name?: string, nameRu?: string | null, displayName?: string | null } | null | undefined} city
 * @param {string} language
 */
export function getLocalizedCityForms(city, language) {
  if (!city?.name) return null
  if (language === 'ru') return getCityNameForms(city.name, city.nameRu)

  const name = city.displayName ?? city.name
  return { nominative: name, accusative: name, instrumental: name }
}

/**
 * "3 places" in the current language (plural rules come from the locale).
 * @param {import('i18next').TFunction} t
 * @param {number} count
 */
export function pluralizePlaces(t, count) {
  return t('common.places', { count })
}
