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

/** Russian plural of "место" for a count: 1 место, 3 места, 5 мест. */
export function pluralizePlaces(count) {
  const mod10 = count % 10
  const mod100 = count % 100

  if (mod10 === 1 && mod100 !== 11) return `${count} место`
  if (mod10 >= 2 && mod10 <= 4 && (mod100 < 12 || mod100 > 14))
    return `${count} места`
  return `${count} мест`
}
