import { expect, test } from '@playwright/test'

test.describe('ThemeTrail user flows', () => {
  test('user can switch the route theme', async ({ page }) => {
    await page.goto('/')

    await page
      .getByRole('button', {
        name: /Архитектура XX века/i,
      })
      .click()

    await expect(page.locator('.route-header h2')).toHaveText(
      'Архитектура XX века',
    )
  })

  test('user can mark the start on the map, for example a hotel, and plan a walk', async ({
    page,
  }) => {
    await page.route('**/tile.openstreetmap.org/**', (route) =>
      route.fulfill({ status: 204 }),
    )
    await page.goto('/')

    await page.getByLabel('Точка на карте').check()
    const map = page.locator('.start-point-map .leaflet-container')
    await expect(map).toBeVisible()
    await map.click({ position: { x: 120, y: 120 } })
    await expect(
      page.getByText('Точка старта отмечена на карте.'),
    ).toBeVisible()
    await expect(page.locator('.start-point-map .start-marker')).toHaveCount(1)

    await page.getByLabel('Время на прогулку').selectOption('60')
    await page.getByRole('button', { name: /Рассчитать прогулку/i }).click()

    await expect(
      page.getByRole('heading', { name: 'Ваша прогулка' }),
    ).toBeVisible()
    await expect(page.locator('.planned-walk-summary')).toContainText(/из 1 ч/)
  })
})

test.describe('ThemeTrail catalogue and recommendations (mock API)', () => {
  test('catalogue search and sorting are reflected in the URL and the list', async ({
    page,
  }) => {
    await page.goto('/routes')

    const cards = page.getByRole('list', { name: 'Маршруты' }).getByRole('link')
    await expect(cards).toHaveCount(3)

    await page.getByLabel('Сортировка').selectOption('title-desc')
    await expect(page).toHaveURL(/sort=title-desc/)
    await expect(cards.first()).toContainText('Исторический Вильнюс')

    await page.getByLabel('Поиск маршрута').fill('собор')
    await expect(page).toHaveURL(/q=/)
    await expect(cards).toHaveCount(1)
    await expect(cards.first()).toContainText('Исторический Вильнюс')
  })

  test('user opens a route by id and sees ordered places; unknown id shows not-found', async ({
    page,
  }) => {
    await page.goto('/routes')
    await page.getByRole('link', { name: /Исторический Вильнюс/ }).click()

    await expect(page).toHaveURL(/\/routes\/1$/)
    await expect(
      page.getByRole('heading', { level: 1, name: 'Исторический Вильнюс' }),
    ).toBeVisible()
    await expect(page.getByRole('heading', { level: 3 }).first()).toHaveText(
      'Кафедральный собор',
    )

    await page.goto('/routes/9999')
    await expect(page.getByText('Маршрут не найден.')).toBeVisible()
  })

  test('planner sends the start in a POST body and shows the planned walk', async ({
    page,
  }) => {
    await page.goto('/')

    await page
      .getByLabel('Место, откуда начать')
      .selectOption({ label: 'Кафедральный собор' })
    await page.getByLabel('Время на прогулку').selectOption('90')
    const request = page.waitForRequest(
      (r) => r.url().endsWith('/api/routes/plan') && r.method() === 'POST',
    )
    await page.getByRole('button', { name: /Рассчитать прогулку/i }).click()

    const body = (await request).postDataJSON()
    expect(body).toMatchObject({ cityId: 1, themeId: 1, durationMinutes: 90 })
    expect(typeof body.start.latitude).toBe('number')
    expect((await request).url()).not.toMatch(/54\.|25\./)

    await expect(
      page.getByRole('heading', { name: 'Ваша прогулка' }),
    ).toBeVisible()
    const stops = page
      .getByRole('list', { name: 'Порядок посещения' })
      .getByRole('listitem')
    await expect(stops.first()).toContainText('Старт')
    await expect(stops.nth(1)).toContainText('Кафедральный собор')
    await expect(page.getByText(/время приблизительное/)).toBeVisible()
    await expect(page.locator('.start-marker')).toHaveCount(1)
    await expect(
      page.getByRole('link', { name: 'Открыть в конструкторе' }),
    ).toHaveAttribute('href', /^\/builder\?places=[\d,]+&mode=walking$/)
  })
})

// Regression: a place card must open fully inside the map and stay clear of the
// full-screen button (it used to be cut off at the top, mostly in car mode).
async function expectPopupInsideMap(page) {
  await expect
    .poll(
      () =>
        page.evaluate(() => {
          const map = document
            .querySelector('.leaflet-container')
            .getBoundingClientRect()
          const popup = document
            .querySelector('.leaflet-popup')
            ?.getBoundingClientRect()
          const button = document
            .querySelector('.map-fullscreen-toggle')
            .getBoundingClientRect()
          if (!popup) return 'no popup'
          if (popup.top < map.top) return 'cut off at the top'
          if (popup.bottom > map.bottom) return 'cut off at the bottom'
          const overlaps =
            popup.left < button.right &&
            popup.right > button.left &&
            popup.top < button.bottom &&
            popup.bottom > button.top
          return overlaps ? 'under the full-screen button' : 'ok'
        }),
      { timeout: 5000 },
    )
    .toBe('ok')
}

test.describe('ThemeTrail route map (mock API)', () => {
  test.beforeEach(async ({ page }) => {
    // Keep the test hermetic: never request real OpenStreetMap tiles.
    await page.route('**/*.tile.openstreetmap.org/**', (route) =>
      route.fulfill({ status: 204 }),
    )
  })

  test('route page renders the map, numbered markers and the walking path', async ({
    page,
  }) => {
    await page.goto('/routes/1')

    const map = page.getByRole('region', {
      name: 'Интерактивная карта маршрута',
    })
    await expect(map.locator('.leaflet-container')).toBeVisible()
    await expect(map.locator('.route-marker')).toHaveCount(4)
    await expect(map.locator('.route-marker').first()).toHaveText('1')
    await expect(map.locator('.route-marker').last()).toHaveText('4')
    // Regression (DEF-07): markers were unlabelled until the first re-render.
    await expect(map.locator('.route-marker').first()).toHaveAttribute(
      'aria-label',
      /^Точка 1: /,
    )
    await expect(map.locator('path.route-line-path')).toHaveCount(1)
    await expect(page.getByText(/FOSSGIS \/ OSRM/)).toBeVisible()
    await expect(map.getByRole('link', { name: 'OpenStreetMap' })).toBeVisible()
    // OSM blocks tile requests without a Referer; the production site sends
    // Referrer-Policy: no-referrer, so tiles must override it.
    const tile = map.locator('img.leaflet-tile').first()
    await expect(tile).toHaveAttribute(
      'src',
      /^https:\/\/tile\.openstreetmap\.org\/\d+\/\d+\/\d+\.png$/,
    )
    await expect(tile).toHaveAttribute(
      'referrerpolicy',
      'strict-origin-when-cross-origin',
    )
  })

  test('clicking a list item opens the popup; clicking a marker highlights the item', async ({
    page,
  }) => {
    await page.goto('/routes/1')
    await expect(page.locator('.route-marker')).toHaveCount(4)

    await page.getByRole('button', { name: '2. Башня Гедимина' }).click()
    const popup = page.locator('.leaflet-popup')
    await expect(popup).toBeVisible()
    await expect(popup).toContainText('Башня Гедимина')
    await expect(popup).toContainText('Mock Author 2')

    await page.locator('.route-marker').nth(2).click()
    await expect(
      page.locator('.leaflet-popup', { hasText: 'Вильнюсский университет' }),
    ).toBeVisible()
    await expect(page.locator('#stop-3')).toHaveAttribute(
      'aria-current',
      'true',
    )
  })

  test('place cards open fully inside the map in walking and car mode', async ({
    page,
  }) => {
    await page.goto('/routes/1')
    await expect(page.locator('.route-marker')).toHaveCount(4)
    for (const mode of ['Пешком', 'Авто']) {
      await page.getByRole('radio', { name: mode }).check()
      for (const stop of ['1. Кафедральный собор', '2. Башня Гедимина']) {
        await page.getByRole('button', { name: stop }).click()
        await expectPopupInsideMap(page)
      }
    }
  })

  test('shows the user location and the nearest stop after an explicit click', async ({
    page,
    context,
  }) => {
    await context.grantPermissions(['geolocation'])
    await context.setGeolocation({
      latitude: 54.6872,
      longitude: 25.2797,
      accuracy: 50,
    })
    await page.goto('/routes/1')
    await expect(page.locator('.route-marker')).toHaveCount(4)
    await expect(page.locator('.user-marker')).toHaveCount(0)

    await page
      .getByRole('button', { name: 'Показать моё местоположение' })
      .click()

    await expect(
      page.getByText(/Ближайшая остановка: .+ по прямой/),
    ).toBeVisible()
    await expect(page.getByLabel('Ваше местоположение')).toBeVisible()
    await expect(page.locator('.user-marker')).toHaveCount(1)
    await expect(page.locator('path.user-accuracy')).toHaveCount(1)
  })

  test('route without a path shows a dashed approximate line', async ({
    page,
  }) => {
    // The mock answers 503 for walking directions of a route without a path.
    await page.goto('/routes/2')

    await expect(page.locator('path.route-line-approximate')).toHaveCount(1)
    await expect(page.getByText(/приблизительная прямая/)).toBeVisible()
  })

  test('switching the travel mode redraws the route and keeps the places', async ({
    page,
  }) => {
    await page.goto('/routes/1')
    await expect(page.getByText(/^Пешеходный маршрут\./)).toBeVisible()

    await page.getByRole('radio', { name: 'Авто' }).check()

    await expect(page).toHaveURL(/\/routes\/1\?mode=driving$/)
    await expect(page.getByRole('radio', { name: 'Авто' })).toBeChecked()
    await expect(page.getByText(/без учёта пробок/)).toBeVisible()
    await expect(page.locator('path.route-line-path')).toHaveCount(1)
    await expect(page.locator('path.route-line-foot')).toHaveCount(1)
    await expect(page.locator('.route-marker')).toHaveCount(4)
    await expect(page.getByText(/Подъезда к месту нет/)).toBeVisible()

    // Keyboard: arrow keys move between the radio options.
    await page.getByRole('radio', { name: 'Авто' }).focus()
    await page.keyboard.press('ArrowLeft')
    await expect(page.getByRole('radio', { name: 'Велосипед' })).toBeChecked()
    await expect(page.getByText(/^Велосипедный маршрут\./)).toBeVisible()
  })
})

test.describe('Home page follows the city selected in the header (mock API)', () => {
  test('switching the city replaces hero, themes, route and places', async ({
    page,
  }) => {
    await page.goto('/')

    const h1 = page.getByRole('heading', { level: 1 })
    const themeTitles = page.locator('.themes-grid .theme-card h3')
    const placeTitles = page.locator('.places-grid h3')

    await expect(h1).toContainText('Откройте Вильнюс')
    await expect(themeTitles.first()).toHaveText('Исторический Вильнюс')
    await expect(placeTitles.first()).toHaveText('Кафедральный собор')

    await page.getByLabel('Город').selectOption({ label: 'Riga' })

    await expect(h1).toContainText('Откройте Ригу')
    await expect(page.locator('.hero-badge')).toContainText('Рига')
    await expect(page.locator('.hero-attribution')).toContainText('CC')
    await expect(themeTitles).toHaveCount(3)
    await expect(themeTitles.first()).toContainText('Риг')
    await expect(page.locator('.route-header h2')).toContainText('Риг')
    await expect(placeTitles).toHaveCount(2)
    await expect(page.locator('main')).not.toContainText('Вильнюс')
  })

  test('the selected route opens its full page with the map', async ({
    page,
  }) => {
    await page.goto('/')
    await page.getByLabel('Город').selectOption({ label: 'Riga' })

    const title = page.locator('.route-header h2')
    await expect(title).toContainText('Риг')
    const routeTitle = await title.textContent()

    await page.getByRole('link', { name: /Открыть маршрут на карте/ }).click()

    await expect(page).toHaveURL(/\/routes\/\d+$/)
    await expect(
      page.getByRole('heading', { level: 1, name: routeTitle }),
    ).toBeVisible()
    await expect(page.locator('.route-marker')).toHaveCount(2)
  })

  test('the planner uses the selected city', async ({ page }) => {
    await page.goto('/')
    await page.getByLabel('Город').selectOption({ label: 'Riga' })
    await expect(page.locator('.route-header h2')).toContainText('Риг')

    await page
      .getByLabel('Место, откуда начать')
      .selectOption({ label: 'Рижский замок' })
    const request = page.waitForRequest((r) =>
      r.url().endsWith('/api/routes/plan'),
    )
    await page.getByRole('button', { name: /Рассчитать прогулку/i }).click()

    expect((await request).postDataJSON().cityId).toBe(2)
    await expect(
      page
        .getByRole('list', { name: 'Порядок посещения' })
        .getByRole('listitem')
        .nth(1),
    ).toContainText('Рижский замок')
  })
})

test.describe('ThemeTrail favorites (mock API)', () => {
  test.beforeEach(async ({ page }) => {
    await page.route('**/*.tile.openstreetmap.org/**', (route) =>
      route.fulfill({ status: 204 }),
    )
  })

  test('a favorite route persists after reload and can be removed', async ({
    page,
  }) => {
    await page.goto('/routes/1')
    await page
      .getByRole('button', {
        name: /Добавить «Исторический Вильнюс» в избранное/,
      })
      .click()

    await page
      .getByRole('link', { name: /Избранное/ })
      .first()
      .click()
    await expect(page).toHaveURL(/\/favorites$/)

    const list = page.getByRole('list', { name: 'Избранные маршруты' })
    await expect(list).toContainText('Исторический Вильнюс')

    await page.reload()
    await expect(list).toContainText('Исторический Вильнюс')

    await page
      .getByRole('button', {
        name: /Убрать «Исторический Вильнюс» из избранного/,
      })
      .click()
    await expect(page.getByText(/В избранном пока ничего нет/)).toBeVisible()
  })
})

test.describe('ThemeTrail custom route builder (mock API)', () => {
  test.beforeEach(async ({ page }) => {
    await page.route('**/*.tile.openstreetmap.org/**', (route) =>
      route.fulfill({ status: 204 }),
    )
  })

  test('user builds, saves and reopens a custom route', async ({ page }) => {
    await page.goto('/builder')
    await expect(
      page.getByRole('heading', { level: 1, name: 'Свой маршрут' }),
    ).toBeVisible()

    for (const place of [
      'Кафедральный собор',
      'Башня Гедимина',
      'Вильнюсский университет',
    ]) {
      await page
        .getByRole('button', { name: `Добавить «${place}» в маршрут` })
        .click()
    }

    const stops = page
      .getByRole('list', { name: 'Выбранные остановки' })
      .getByRole('listitem')
    await expect(stops).toHaveCount(3)
    await expect(page).toHaveURL(/\/builder\?places=\d+,\d+,\d+&mode=walking/)

    // Reorder with the keyboard-accessible buttons.
    await page
      .getByRole('button', { name: 'Поднять «Вильнюсский университет» выше' })
      .click()
    await expect(stops.nth(1)).toContainText('Вильнюсский университет')

    // The computed line (not a straight approximation) and the statistics.
    const map = page.getByRole('region', {
      name: 'Интерактивная карта маршрута',
    })
    await expect(map.locator('.route-marker')).toHaveCount(3)
    await expect(map.locator('path.route-line-path')).toHaveCount(1)
    await expect(page.getByText(/^Всего: /)).toBeVisible()
    await expect(page.getByText(/^До следующей остановки: /)).toHaveCount(2)

    await page.getByLabel('Название маршрута').fill('Мой день')
    await page.getByRole('button', { name: 'Сохранить маршрут' }).click()
    await expect(page.getByText('Маршрут «Мой день» сохранён.')).toBeVisible()

    await page.goto('/builder')
    await expect(stops).toHaveCount(0)
    await page
      .getByRole('button', { name: 'Открыть маршрут «Мой день»' })
      .click()
    await expect(stops).toHaveCount(3)
    await expect(stops.nth(1)).toContainText('Вильнюсский университет')
    await expect(map.locator('path.route-line-path')).toHaveCount(1)
  })
})

test.describe('ThemeTrail catalogue filters, GPX and fullscreen (mock API)', () => {
  test.beforeEach(async ({ page }) => {
    await page.route('**/*.tile.openstreetmap.org/**', (route) =>
      route.fulfill({ status: 204 }),
    )
  })

  test('distance filter narrows the catalogue, is kept in the URL and can be reset', async ({
    page,
  }) => {
    await page.goto('/routes')
    const cards = page.getByRole('list', { name: 'Маршруты' }).getByRole('link')
    await expect(cards).toHaveCount(3)
    await expect(page.getByText('Найдено 3 маршрута')).toBeVisible()

    await page.getByLabel('Расстояние').selectOption('2-4')
    await expect(page).toHaveURL(/distance=2-4/)
    await expect(cards).toHaveCount(1)
    await expect(page.getByText('Найден 1 маршрут')).toBeVisible()

    await page.getByRole('button', { name: 'Сбросить фильтры' }).click()
    await expect(page).not.toHaveURL(/distance=/)
    await expect(cards).toHaveCount(3)
  })

  test('route page downloads a GPX file with the stops and a track', async ({
    page,
  }) => {
    await page.goto('/routes/1')
    await expect(page.locator('.route-marker')).toHaveCount(4)

    const downloadPromise = page.waitForEvent('download')
    await page.getByRole('button', { name: 'Скачать GPX' }).click()
    const download = await downloadPromise

    expect(download.suggestedFilename()).toMatch(/\.gpx$/)
    const path = await download.path()
    const { readFile } = await import('node:fs/promises')
    const xml = await readFile(path, 'utf8')
    expect(xml).toContain('<trkpt')
    expect(xml).toContain('Кафедральный собор')
    expect(xml).toContain('Башня Гедимина')
  })

  test('map full screen toggle changes its state and keeps focus', async ({
    page,
  }) => {
    await page.goto('/routes/1')
    await expect(page.locator('.route-marker')).toHaveCount(4)

    const toggle = page.getByRole('button', { name: 'Во весь экран' })
    await expect(toggle).toHaveAttribute('aria-pressed', 'false')
    await toggle.click()

    const exit = page.getByRole('button', {
      name: 'Выйти из полноэкранного режима',
    })
    await expect(exit).toHaveAttribute('aria-pressed', 'true')
    await expect(exit).toBeFocused()

    await exit.click()
    await expect(
      page.getByRole('button', { name: 'Во весь экран' }),
    ).toHaveAttribute('aria-pressed', 'false')
  })
})
