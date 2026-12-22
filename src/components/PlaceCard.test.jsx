import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it } from 'vitest'

import PlaceCard from './PlaceCard'

const place = {
  name: 'Кафедральный собор',
  description: 'Главный католический храм Литвы.',
  address: 'Katedros a. 1, Vilnius',
  imageUrl: 'https://upload.wikimedia.org/cathedral.jpg',
  imageAlt: 'Фасад собора',
}

function renderCard(props = {}) {
  return render(
    <ol>
      <PlaceCard place={place} index={0} {...props} />
    </ol>,
  )
}

describe('PlaceCard', () => {
  it('shows the zero-padded order number, name, description and address', () => {
    renderCard({ index: 8 })

    expect(screen.getByText('09')).toBeInTheDocument()
    expect(
      screen.getByRole('heading', { level: 3, name: place.name }),
    ).toBeInTheDocument()
    expect(screen.getByText(place.description)).toBeInTheDocument()
    expect(screen.getByText(place.address)).toBeInTheDocument()
    expect(screen.getByAltText('Фасад собора')).toHaveAttribute(
      'loading',
      'lazy',
    )
  })

  it('renders an accessible placeholder when the place has no image', () => {
    renderCard({ place: { ...place, imageUrl: null, imageAlt: null } })

    expect(
      screen.getByRole('img', {
        name: 'Фото: Кафедральный собор (нет изображения)',
      }),
    ).toBeInTheDocument()
  })

  it('uses a real button in the heading instead of a button role on the card', () => {
    const { container } = renderCard()

    const heading = screen.getByRole('heading', { level: 3, name: place.name })
    const button = within(heading).getByRole('button', { name: place.name })
    expect(button).toHaveAttribute('type', 'button')
    expect(button).toHaveAttribute('aria-haspopup', 'dialog')
    expect(container.querySelector('article')).not.toHaveAttribute('role')
  })

  it('opens the dialog when the card is clicked outside the button', async () => {
    const user = userEvent.setup()
    const { container } = renderCard()

    await user.click(container.querySelector('.place-address'))

    expect(screen.getByRole('dialog', { name: place.name })).toBeInTheDocument()
  })

  it('opens a modal dialog on click, focuses the close button and locks scrolling', async () => {
    const user = userEvent.setup()
    renderCard()

    await user.click(screen.getByRole('button', { name: /Кафедральный собор/ }))

    const dialog = screen.getByRole('dialog', { name: place.name })
    expect(dialog).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Закрыть' })).toHaveFocus()
    expect(document.body.style.overflow).toBe('hidden')
  })

  it.each(['{Enter}', ' '])(
    'opens the dialog from the keyboard with %s',
    async (key) => {
      const user = userEvent.setup()
      renderCard()

      screen.getByRole('button', { name: /Кафедральный собор/ }).focus()
      await user.keyboard(key)

      expect(screen.getByRole('dialog')).toBeInTheDocument()
    },
  )

  it('ignores other keys on the card', async () => {
    const user = userEvent.setup()
    renderCard()

    screen.getByRole('button', { name: /Кафедральный собор/ }).focus()
    await user.keyboard('a')

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  it('closes with Escape, restores scrolling and returns focus to the card', async () => {
    const user = userEvent.setup()
    renderCard()
    const card = screen.getByRole('button', { name: /Кафедральный собор/ })

    await user.click(card)
    await user.keyboard('{Escape}')

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
    expect(document.body.style.overflow).toBe('')
    expect(card).toHaveFocus()
  })

  it('closes with the close button and with a backdrop click, but not with a click inside', async () => {
    const user = userEvent.setup()
    renderCard()
    const card = screen.getByRole('button', { name: /Кафедральный собор/ })

    await user.click(card)
    await user.click(screen.getByRole('button', { name: 'Закрыть' }))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()

    await user.click(card)
    await user.click(
      screen.getByRole('heading', { level: 2, name: place.name }),
    )
    expect(screen.getByRole('dialog')).toBeInTheDocument()

    await user.click(document.querySelector('.place-modal-backdrop'))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })
})

describe('PlaceCard photo licence', () => {
  const attributed = {
    ...place,
    imageAttribution: {
      author: 'Jane Doe',
      license: 'CC BY-SA 4.0',
      licenseUrl: 'https://creativecommons.org/licenses/by-sa/4.0/',
      sourceUrl: 'https://commons.wikimedia.org/wiki/File:Example.jpg',
    },
  }

  it('shows the licence outside the clickable card and in the dialog', async () => {
    const user = userEvent.setup()
    render(
      <ol>
        <PlaceCard place={attributed} index={0} />
      </ol>,
    )

    const card = screen.getByRole('button', { name: /Кафедральный собор/ })
    expect(within(card).queryByRole('link')).toBeNull()
    expect(screen.getByRole('link', { name: 'CC BY-SA 4.0' })).toHaveAttribute(
      'href',
      attributed.imageAttribution.licenseUrl,
    )

    await user.click(card)
    const dialog = screen.getByRole('dialog')
    expect(within(dialog).getByText(/Jane Doe/)).toBeInTheDocument()
  })
})
