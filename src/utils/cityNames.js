// Russian display names for the catalogue cities. The API returns English
// names; the interface is in Russian and needs the grammatical cases used on
// the home page ("Откройте Прагу", "познакомьтесь с Прагой").
const CITY_NAMES_RU = {
  Berlin: ['Берлин', 'Берлин', 'Берлином'],
  Budapest: ['Будапешт', 'Будапешт', 'Будапештом'],
  Kraków: ['Краков', 'Краков', 'Краковом'],
  Paris: ['Париж', 'Париж', 'Парижем'],
  Prague: ['Прага', 'Прагу', 'Прагой'],
  Riga: ['Рига', 'Ригу', 'Ригой'],
  Rome: ['Рим', 'Рим', 'Римом'],
  Vienna: ['Вена', 'Вену', 'Веной'],
  Vilnius: ['Вильнюс', 'Вильнюс', 'Вильнюсом'],
  Warsaw: ['Варшава', 'Варшаву', 'Варшавой'],
}

/**
 * @param {string | null | undefined} name City name as returned by the API.
 * @returns {{ nominative: string, accusative: string, instrumental: string } | null}
 *   Russian forms, or the API name unchanged for a city without a translation.
 */
export function getCityNameForms(name) {
  if (!name) return null

  const [nominative, accusative, instrumental] = CITY_NAMES_RU[name] ?? [
    name,
    name,
    name,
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
