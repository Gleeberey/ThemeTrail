// Opt-in suite: runs against the real ASP.NET Core API through the Vite
// proxy. Start the API first and run `E2E_REAL_API=1 npx playwright test`.
import { expect, test } from '@playwright/test'

test.describe('ThemeTrail against the real API', () => {
  test('city selector and catalogue show seeded data', async ({ page }) => {
    await page.goto('/routes')

    await expect(page.getByLabel('Город')).toContainText('Vilnius')

    const cards = page.getByRole('list', { name: 'Маршруты' }).getByRole('link')
    await expect(cards.first()).toBeVisible()
    expect(await cards.count()).toBeGreaterThanOrEqual(3)
  })

  test('search narrows the catalogue and a route page opens', async ({
    page,
  }) => {
    await page.goto('/routes')
    await page.getByLabel('Поиск маршрута').fill('собор')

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

  test('planner returns real recommendations', async ({ page }) => {
    await page.goto('/')
    await page.getByLabel('Стартовая точка').fill('Hotel Vilnia')
    await page.getByRole('button', { name: /Применить параметры/i }).click()

    await expect(
      page
        .getByRole('list', { name: 'Рекомендации' })
        .getByRole('link')
        .first(),
    ).toBeVisible()
  })
})
