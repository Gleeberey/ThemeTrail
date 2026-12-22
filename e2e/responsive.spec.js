import { expect, test } from '@playwright/test'

// Responsive layout checks, run by the mobile projects in playwright.config.js
// (Pixel 7 phone and Galaxy Tab S4 emulation: viewport, scale factor, touch).

async function expectNoHorizontalOverflow(page) {
  const { scrollWidth, innerWidth } = await page.evaluate(() => ({
    scrollWidth: document.documentElement.scrollWidth,
    innerWidth: window.innerWidth,
  }))
  expect(scrollWidth).toBeLessThanOrEqual(innerWidth)
}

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

test.describe('Responsive layout', () => {
  test.beforeEach(async ({ page }) => {
    await page.route('**/*.tile.openstreetmap.org/**', (route) =>
      route.fulfill({ status: 204 }),
    )
  })

  test('home page fits the screen and the planner is usable', async ({
    page,
  }) => {
    await page.goto('/')
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
    await expect(page.locator('.places-grid h3').first()).toBeVisible()
    await expectNoHorizontalOverflow(page)

    await page.getByLabel('Город').selectOption({ label: 'Riga' })
    await expect(page.getByRole('heading', { level: 1 })).toContainText('Ригу')
    await expect(page.locator('.places-grid h3')).toHaveCount(2)
    await expectNoHorizontalOverflow(page)

    await page
      .getByLabel('Место, откуда начать')
      .selectOption({ label: 'Рижский замок' })
    await page.getByRole('button', { name: /Рассчитать прогулку/i }).click()
    await expect(
      page.getByRole('heading', { name: 'Ваша прогулка' }),
    ).toBeVisible()
    await expect(page.locator('.planned-walk .leaflet-container')).toBeVisible()
    await expectNoHorizontalOverflow(page)
  })

  test('catalogue cards stack in one column', async ({ page }) => {
    await page.goto('/routes')
    const cards = page.getByRole('list', { name: 'Маршруты' }).getByRole('link')
    await expect(cards).toHaveCount(3)
    await expectNoHorizontalOverflow(page)

    const [first, second] = await Promise.all([
      cards.nth(0).boundingBox(),
      cards.nth(1).boundingBox(),
    ])
    expect(second.y).toBeGreaterThan(first.y + first.height - 1)
  })

  test('route page shows the map and the list without overflow; tapping a stop opens its popup', async ({
    page,
  }) => {
    await page.goto('/routes/1')
    const map = page.getByRole('region', {
      name: 'Интерактивная карта маршрута',
    })
    await expect(map).toBeVisible()
    await expect(map.locator('.route-marker')).toHaveCount(4)
    await expectNoHorizontalOverflow(page)

    const box = await map.boundingBox()
    const viewport = page.viewportSize()
    expect(box.width).toBeLessThanOrEqual(viewport.width)
    expect(box.height).toBeGreaterThan(200)

    await page.getByRole('button', { name: '2. Башня Гедимина' }).tap()
    await expect(page.locator('.leaflet-popup')).toContainText('Башня Гедимина')
  })

  test('place cards open fully inside the map in walking and car mode', async ({
    page,
  }) => {
    await page.goto('/routes/1')
    await expect(page.locator('.route-marker')).toHaveCount(4)
    for (const mode of ['Пешком', 'Авто']) {
      await page.getByRole('radio', { name: mode }).check()
      for (const stop of ['1. Кафедральный собор', '2. Башня Гедимина']) {
        await page.getByRole('button', { name: stop }).tap()
        await expectPopupInsideMap(page)
      }
    }
  })

  for (const width of [360, 412]) {
    test(`no horizontal overflow at ${width}px and new buttons are touch sized`, async ({
      page,
    }) => {
      await page.setViewportSize({ width, height: 800 })
      for (const path of [
        '/',
        '/routes',
        '/routes/1',
        '/builder?places=1,2,3',
        '/favorites',
      ]) {
        await page.goto(path)
        await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
        await expectNoHorizontalOverflow(page)
      }

      await page.goto('/routes/1')
      await expect(page.locator('.route-marker')).toHaveCount(4)
      for (const name of ['Поделиться', 'Скачать GPX', 'Во весь экран']) {
        const box = await page.getByRole('button', { name }).boundingBox()
        expect(box.height).toBeGreaterThanOrEqual(44)
        expect(box.width).toBeGreaterThanOrEqual(44)
      }
    })
  }
})
