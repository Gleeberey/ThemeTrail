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

    await page.getByLabel('Стартовая точка').fill('Hotel Vilnia')
    await page.getByRole('button', { name: /Применить параметры/i }).click()
    await expect(page.locator('.form-success')).toBeVisible()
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
})
