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

  test('user can configure walking route parameters', async ({ page }) => {
    await page.goto('/')

    await page.getByLabel('Стартовая точка').fill('Hotel Vilnia')

    await page.getByLabel('Продолжительность').selectOption('90')

    await page
      .getByRole('button', {
        name: /Применить параметры/i,
      })
      .click()

    const successMessage = page.locator('.form-success')

    await expect(successMessage).toBeVisible()
    await expect(successMessage).toContainText('Hotel Vilnia')
    await expect(successMessage).toContainText('90 минут')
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

  test('planner submits to the recommendations endpoint and lists results', async ({
    page,
  }) => {
    await page.goto('/')

    await page.getByLabel('Стартовая точка').fill('Hotel Vilnia')
    const request = page.waitForRequest(
      (r) =>
        r.url().endsWith('/api/routes/recommendations') &&
        r.method() === 'POST',
    )
    await page.getByRole('button', { name: /Применить параметры/i }).click()

    expect((await request).postDataJSON()).toEqual({
      cityId: 1,
      preferredThemeIds: [1],
      limit: 5,
    })
    await expect(
      page.getByRole('list', { name: 'Рекомендации' }).getByRole('link'),
    ).toHaveText(/1\. Исторический Вильнюс/)
  })
})
