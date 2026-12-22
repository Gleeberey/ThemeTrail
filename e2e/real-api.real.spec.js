// Opt-in suite: runs against the real ASP.NET Core API through the Vite
// proxy. Start the API first and run `E2E_REAL_API=1 npx playwright test`.
import { expect, test } from '@playwright/test'

test.describe('ThemeTrail against the real API', () => {
  test('city selector and catalogue show seeded data', async ({ page }) => {
    await page.goto('/routes')

    // The Russian interface shows localised city names (displayName).
    await expect(page.getByLabel('Город')).toContainText('Вильнюс')

    const cards = page.getByRole('list', { name: 'Маршруты' }).getByRole('link')
    await expect(cards.first()).toBeVisible()
    expect(await cards.count()).toBeGreaterThanOrEqual(3)
  })

  test('search narrows the catalogue and a route page opens', async ({
    page,
  }) => {
    await page.goto('/routes')
    // The catalogue lists the routes of the selected city.
    await page.getByLabel('Город').selectOption({ label: 'Вильнюс' })
    await page.getByLabel('Поиск маршрута').fill('Острой брамы')

    const cards = page.getByRole('list', { name: 'Маршруты' }).getByRole('link')
    await expect(cards).toHaveCount(1)
    await cards.first().click()

    await expect(page).toHaveURL(/\/routes\/\d+$/)
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
  })

  test('unknown route id shows the not-found state', async ({ page }) => {
    await page.goto('/routes/999999')
    await expect(page.getByText('Маршрут не найден.')).toBeVisible()
  })

  test('home page follows every city selected in the header', async ({
    page,
  }) => {
    await page.goto('/')
    const select = page.getByLabel('Город')
    await expect(select.locator('option')).toHaveCount(30)
    const cityIds = await select
      .locator('option')
      .evaluateAll((options) => options.map((option) => option.value))

    const h1 = page.getByRole('heading', { level: 1 })
    const seenHeadings = new Set()

    for (const cityId of cityIds) {
      await select.selectOption(cityId)
      const name = await select.locator('option:checked').textContent()

      const routeTitle = page.locator('.route-header h2')
      await expect(routeTitle).toBeVisible()
      // A theme is omitted where too few verifiable places exist.
      await expect(
        page.locator('.themes-grid .theme-card').first(),
      ).toBeVisible()
      const themeCount = await page.locator('.themes-grid .theme-card').count()
      expect(themeCount, `${name}: themes`).toBeGreaterThanOrEqual(2)
      expect(themeCount, `${name}: themes`).toBeLessThanOrEqual(3)
      await expect(page.locator('.hero-city-description')).not.toBeEmpty()
      expect(
        await page.locator('.places-grid h3').count(),
        `${name}: places`,
      ).toBeGreaterThan(0)
      await expect(page.locator('.hero-image img')).toHaveAttribute(
        'src',
        /^https:\/\/(upload|thumb)\.wikimedia\.org\//,
      )
      await expect(page.locator('.hero-attribution')).toContainText(
        /CC|Public domain/i,
      )
      await expect(
        page.getByRole('link', { name: /Открыть маршрут на карте/ }),
      ).toHaveAttribute('href', /\/routes\/\d+$/)

      seenHeadings.add(await h1.textContent())
    }

    expect(seenHeadings.size).toBe(cityIds.length)
  })

  test('planner returns a real planned walk within the time budget', async ({
    page,
  }) => {
    await page.goto('/')
    const start = page.getByLabel('Место, откуда начать')
    await expect(start.locator('option').nth(1)).toBeAttached()
    await start.selectOption({ index: 1 })
    await page.getByLabel('Время на прогулку').selectOption('120')
    const response = page.waitForResponse((r) =>
      r.url().endsWith('/api/routes/plan'),
    )
    await page.getByRole('button', { name: /Рассчитать прогулку/i }).click()

    const plan = await (await response).json()
    expect(plan.stops.length).toBeGreaterThan(0)
    expect(plan.totalMinutes).toBeLessThanOrEqual(120 + 10)
    await expect(
      page.getByRole('heading', { name: 'Ваша прогулка' }),
    ).toBeVisible()
  })
})
