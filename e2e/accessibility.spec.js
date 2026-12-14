import AxeBuilder from '@axe-core/playwright'
import { expect, test } from '@playwright/test'

// Automated WCAG 2.1 A/AA checks with axe-core on the key screens (mock API).
// axe finds roughly a third of accessibility issues; keyboard and screen-reader
// behaviour is covered by the functional tests and the manual checklist.

const WCAG_TAGS = ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']

async function expectNoViolations(page) {
  const results = await new AxeBuilder({ page }).withTags(WCAG_TAGS).analyze()
  const summary = results.violations.map(
    (v) => `${v.id} (${v.impact}): ${v.nodes.length} node(s) - ${v.help}`,
  )
  expect(summary).toEqual([])
}

test.describe('Accessibility (axe-core, WCAG 2.1 AA)', () => {
  test.beforeEach(async ({ page }) => {
    await page.route('**/*.tile.openstreetmap.org/**', (route) =>
      route.fulfill({ status: 204 }),
    )
  })

  test('home page', async ({ page }) => {
    await page.goto('/')
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
    // The home page loads the routes of the selected city asynchronously.
    await expect(page.locator('.places-grid h3').first()).toBeVisible()
    await expectNoViolations(page)

    // Same checks after the content is replaced by another city.
    await page.getByLabel('Город').selectOption({ label: 'Riga' })
    await expect(page.locator('.places-grid h3')).toHaveCount(2)
    await expectNoViolations(page)
  })

  test('route catalogue', async ({ page }) => {
    await page.goto('/routes')
    await expect(
      page.getByRole('list', { name: 'Маршруты' }).getByRole('link').first(),
    ).toBeVisible()
    await expectNoViolations(page)
  })

  test('route page with map', async ({ page }) => {
    await page.goto('/routes/1')
    await expect(page.locator('.route-marker')).toHaveCount(4)
    await expectNoViolations(page)
  })

  test('route page with the map in full screen', async ({ page }) => {
    await page.goto('/routes/1')
    await expect(page.locator('.route-marker')).toHaveCount(4)
    await page.getByRole('button', { name: 'Во весь экран' }).click()
    await expect(
      page.getByRole('button', { name: 'Выйти из полноэкранного режима' }),
    ).toHaveAttribute('aria-pressed', 'true')
    await expectNoViolations(page)
  })

  test('favorites page', async ({ page }) => {
    await page.goto('/favorites')
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
    await expectNoViolations(page)
  })

  test('route builder with places in the URL', async ({ page }) => {
    await page.goto('/builder?places=1,2,3&mode=walking')
    await expect(page.locator('.route-marker')).toHaveCount(3)
    await expectNoViolations(page)
  })

  test('skip link is the first focusable element', async ({ page }) => {
    await page.goto('/routes')
    // Wait until the app has rendered (the mock service worker starts first);
    // pressing Tab earlier would focus nothing on a slow machine.
    await expect(
      page.getByRole('list', { name: 'Маршруты' }).getByRole('link'),
    ).toHaveCount(3)
    const skip = page.getByRole('link', {
      name: 'Перейти к основному содержимому',
    })
    await expect(skip).toBeAttached()
    await page.keyboard.press('Tab')
    await expect(skip).toBeFocused()
    await expect(skip).toBeInViewport()
    await page.keyboard.press('Enter')
    await expect(page.locator('#main')).toBeFocused()
  })

  test('not-found route', async ({ page }) => {
    await page.goto('/routes/9999')
    await expect(page.getByText('Маршрут не найден.')).toBeVisible()
    await expectNoViolations(page)
  })
})
