import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router-dom'
import { afterEach, describe, expect, it } from 'vitest'

import i18n from '../i18n'
import Header from './Header'

describe('LanguageSwitch', () => {
  afterEach(async () => {
    await i18n.changeLanguage('ru')
  })

  it('switches the interface to English and updates the html lang', async () => {
    const user = userEvent.setup()
    render(
      <MemoryRouter>
        <Header />
      </MemoryRouter>,
    )

    expect(screen.getByRole('link', { name: 'Маршруты' })).toBeInTheDocument()
    expect(document.documentElement.lang).toBe('ru')

    await user.selectOptions(
      screen.getByRole('combobox', { name: 'Язык интерфейса' }),
      'en',
    )

    expect(await screen.findByRole('link', { name: 'Routes' })).toBeVisible()
    expect(
      screen.getByRole('link', { name: 'Themed routes' }),
    ).toBeInTheDocument()
    expect(
      screen.getByRole('navigation', { name: 'Main navigation' }),
    ).toBeInTheDocument()
    expect(document.documentElement.lang).toBe('en')

    await user.selectOptions(
      screen.getByRole('combobox', { name: 'Interface language' }),
      'ru',
    )
    expect(await screen.findByRole('link', { name: 'Маршруты' })).toBeVisible()
    expect(document.documentElement.lang).toBe('ru')
  })
})
