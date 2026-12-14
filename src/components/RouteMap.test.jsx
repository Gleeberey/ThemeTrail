import { act, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import RouteMap from './RouteMap'

// jsdom has no layout, so Leaflet sees a 0x0 map; these tests check what the
// component renders and wires up (markers, line kind, popups, selection), while
// tiles, panning and real geometry are covered by the Playwright map tests.

const places = [
  {
    id: 10,
    number: 1,
    name: 'Кафедральный собор',
    address: 'Katedros a. 1',
    latitude: 54.6858,
    longitude: 25.2877,
    description: 'Главный храм.',
    imageUrl: 'https://upload.wikimedia.org/a.jpg',
    imageAlt: null,
    imageAttribution: null,
    sourceUrl: 'https://www.wikidata.org/wiki/Q1',
  },
  {
    id: 20,
    number: 2,
    name: 'Башня Гедимина',
    address: null,
    latitude: 54.6867,
    longitude: 25.2906,
    description: 'Замок.',
    imageUrl: null,
    imageAttribution: null,
    sourceUrl: null,
  },
]

const pathLine = {
  kind: 'path',
  positions: [
    [54.6858, 25.2877],
    [54.6862, 25.289],
    [54.6867, 25.2906],
  ],
}

function stubReducedMotion(matches) {
  vi.stubGlobal(
    'matchMedia',
    vi.fn().mockImplementation((query) => ({
      matches,
      media: query,
      addEventListener: () => {},
      removeEventListener: () => {},
    })),
  )
}

function renderMap(props = {}) {
  const onSelect = vi.fn()
  const view = render(
    <RouteMap
      places={places}
      line={pathLine}
      selectedId={null}
      onSelect={onSelect}
      {...props}
    />,
  )
  return { ...view, onSelect }
}

const markers = () => document.querySelectorAll('.route-marker')

describe('RouteMap', () => {
  beforeEach(() => stubReducedMotion(true))
  afterEach(() => vi.unstubAllGlobals())

  it('renders a labelled map region with one numbered marker per place in order', () => {
    renderMap()

    expect(
      screen.getByRole('region', { name: 'Интерактивная карта маршрута' }),
    ).toBeInTheDocument()
    expect([...markers()].map((m) => m.textContent)).toEqual(['1', '2'])
    expect(markers()[0]).toHaveAttribute(
      'aria-label',
      'Точка 1: Кафедральный собор',
    )
  })

  it('adds an unnumbered, labelled user marker and an accuracy circle', () => {
    renderMap({ userPosition: { lat: 54.686, lon: 25.288, accuracy: 40 } })

    expect([...markers()].map((m) => m.textContent)).toEqual(['1', '2'])
    expect(
      document.querySelector('.user-marker[aria-label="Ваше местоположение"]'),
    ).toBeInTheDocument()
    expect(document.querySelectorAll('path.user-accuracy')).toHaveLength(1)
  })

  it('still renders when the user is far from the route', () => {
    renderMap({ userPosition: { lat: 40, lon: -3, accuracy: 0 } })

    expect(document.querySelector('.user-marker')).toBeInTheDocument()
    expect(document.querySelector('path.user-accuracy')).toBeNull()
  })

  it.each([
    ['path', 'route-line-path'],
    ['approximate', 'route-line-approximate'],
  ])('draws a %s line with its own style class', (kind, className) => {
    renderMap({ line: { ...pathLine, kind } })

    expect(document.querySelectorAll(`path.${className}`)).toHaveLength(1)
  })

  it('draws no line when the route has none', () => {
    renderMap({ line: { kind: 'none', positions: [] } })

    expect(document.querySelectorAll('path[class*="route-line"]')).toHaveLength(
      0,
    )
  })

  it('reports the clicked marker to the parent', () => {
    const { onSelect } = renderMap()

    act(() => {
      markers()[1].click()
    })

    expect(onSelect).toHaveBeenCalledWith(20)
  })

  it('opens the popup of the selected place with its details and source link', () => {
    renderMap({ selectedId: 10 })

    const popup = document.querySelector('.leaflet-popup')
    expect(popup).toHaveTextContent('1. Кафедральный собор')
    expect(popup).toHaveTextContent('Katedros a. 1')
    expect(popup.querySelector('img')).toHaveAttribute(
      'alt',
      'Кафедральный собор',
    )
    expect(screen.getByRole('link', { name: 'Источник' })).toHaveAttribute(
      'rel',
      'noopener noreferrer',
    )
    expect(markers()[0]).toHaveClass('is-selected')
  })

  it('renders a popup without optional address, image and source', () => {
    renderMap({ selectedId: 20 })

    const popup = document.querySelector('.leaflet-popup')
    expect(popup).toHaveTextContent('2. Башня Гедимина')
    expect(popup.querySelector('img')).toBeNull()
    expect(popup.querySelector('.route-popup-address')).toBeNull()
  })

  it('clears the selection when the selected popup is closed', () => {
    const { onSelect } = renderMap({ selectedId: 10 })

    act(() => {
      document.querySelector('.leaflet-popup-close-button').click()
    })

    expect(onSelect).toHaveBeenCalledWith(null)
  })

  it('animates to the selection when reduced motion is not requested', () => {
    stubReducedMotion(false)
    const { rerender, onSelect } = renderMap()

    rerender(
      <RouteMap
        places={places}
        line={pathLine}
        selectedId={20}
        onSelect={onSelect}
      />,
    )

    expect(document.querySelector('.leaflet-popup')).toHaveTextContent(
      'Башня Гедимина',
    )
  })
})
