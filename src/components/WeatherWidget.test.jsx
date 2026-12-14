import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { HttpResponse, http } from 'msw'
import { afterEach, describe, expect, it } from 'vitest'

import i18n from '../i18n'

import { problemDetails, weatherFixture } from '../mocks/fixtures'
import { server } from '../mocks/server'
import WeatherWidget from './WeatherWidget'

function serveWeather(build = weatherFixture) {
  const requested = []
  server.use(
    http.get('*/api/weather', ({ request }) => {
      const cityId = Number(new URL(request.url).searchParams.get('cityId'))
      requested.push(cityId)
      return HttpResponse.json(build(cityId))
    }),
  )
  return requested
}

describe('WeatherWidget', () => {
  it('shows current conditions, hourly forecast, advice and attribution', async () => {
    serveWeather()
    render(<WeatherWidget cityId={1} cityName="Вильнюс" hours={3} />)

    expect(await screen.findByText('Пасмурно')).toBeInTheDocument()
    const widget = screen.getByRole('region', { name: 'Погода: Вильнюс' })
    expect(widget).toHaveTextContent('−3°')
    expect(widget).toHaveTextContent('Ощущается−8°')
    expect(widget).toHaveTextContent('Осадки20%')
    expect(widget).toHaveTextContent('Ветер14 км/ч')

    const hours = within(
      screen.getByRole('list', { name: 'Прогноз по часам' }),
    ).getAllByRole('listitem')
    expect(hours).toHaveLength(3)
    expect(hours[1]).toHaveTextContent('18:00')
    expect(hours[1]).toHaveTextContent('35%')

    expect(widget).toHaveTextContent('Возможен снег')
    expect(widget).toHaveTextContent('не гарантия безопасности')
    // 15:05 UTC is 17:05 in Vilnius.
    expect(widget).toHaveTextContent('Обновлено в 17:05 по местному времени')
    expect(
      screen.getByRole('link', { name: 'Weather data by Open-Meteo.com' }),
    ).toHaveAttribute('href', 'https://open-meteo.com/')
    expect(screen.getByRole('link', { name: 'CC BY 4.0' })).toHaveAttribute(
      'href',
      'https://creativecommons.org/licenses/by/4.0/',
    )
  })

  it('omits an unknown precipitation probability instead of inventing one', async () => {
    serveWeather((cityId) => {
      const data = weatherFixture(cityId)
      return {
        ...data,
        current: { ...data.current, precipitationProbability: null },
        walkingAdvice: null,
      }
    })
    render(<WeatherWidget cityId={1} />)

    await screen.findByText('Пасмурно')
    expect(screen.queryByText('Осадки')).toBeNull()
    expect(screen.queryByText(/не гарантия безопасности/)).toBeNull()
  })

  it('shows a moon instead of the sun after dark', async () => {
    serveWeather((cityId) => {
      const weather = weatherFixture(cityId)
      return {
        ...weather,
        current: { ...weather.current, kind: 'clear', isDay: false },
        hourly: [
          { ...weather.hourly[0], kind: 'clear', isDay: true },
          { ...weather.hourly[1], kind: 'clear', isDay: false },
          { ...weather.hourly[2], kind: 'partly-cloudy', isDay: false },
          { ...weather.hourly[3], kind: 'cloudy', isDay: false },
        ],
      }
    })
    render(<WeatherWidget cityId={1} cityName="Вильнюс" />)

    const hours = await screen.findByRole('list', { name: 'Прогноз по часам' })
    expect(
      document.querySelector('.weather-icon').getAttribute('data-icon'),
    ).toBe('clear-night')
    expect(
      [...hours.querySelectorAll('.weather-hour-icon')].map((icon) =>
        icon.getAttribute('data-icon'),
      ),
    ).toEqual(['clear', 'clear-night', 'partly-cloudy-night', 'cloudy'])
  })

  it('shows a loading state first', () => {
    serveWeather()
    render(<WeatherWidget cityId={1} />)

    expect(screen.getByRole('status')).toHaveTextContent('Загружаем погоду')
  })

  it('shows an unavailable state with retry and no weather values when the API fails', async () => {
    const user = userEvent.setup()
    server.use(
      http.get('*/api/weather', () =>
        HttpResponse.json(problemDetails(503, 'Unavailable'), { status: 503 }),
      ),
    )
    render(<WeatherWidget cityId={1} />)

    expect(
      await screen.findByText(/Погода сейчас недоступна/),
    ).toBeInTheDocument()
    expect(screen.queryByText(/°/)).toBeNull()

    serveWeather()
    await user.click(
      screen.getByRole('button', { name: 'Повторить загрузку погоды' }),
    )
    expect(await screen.findByText('Пасмурно')).toBeInTheDocument()
  })

  it('asks for the weather of the given city', async () => {
    const requested = serveWeather()
    const { rerender } = render(<WeatherWidget cityId={1} />)
    await screen.findByText('Пасмурно')

    rerender(<WeatherWidget cityId={2} />)
    await screen.findByText('Пасмурно')

    expect(requested).toEqual([1, 2])
  })

  describe('in English', () => {
    afterEach(() => i18n.changeLanguage('ru'))

    it('translates descriptions and advice by their codes', async () => {
      await i18n.changeLanguage('en')
      serveWeather()
      render(<WeatherWidget cityId={1} cityName="Vilnius" hours={2} />)

      expect(await screen.findByText('Overcast')).toBeInTheDocument()
      const widget = screen.getByRole('region', { name: 'Weather: Vilnius' })
      expect(widget).toHaveTextContent('Feels like')
      expect(widget).toHaveTextContent('Wind14 km/h')
      expect(widget).toHaveTextContent('Snow is possible: wear non-slip shoes')
      expect(widget).toHaveTextContent('Updated at 05:05 PM local time')
      expect(widget).not.toHaveTextContent('Пасмурно')
      expect(widget).not.toHaveTextContent('Возможен снег')
    })

    it('falls back to the API texts for unknown codes', async () => {
      await i18n.changeLanguage('en')
      serveWeather((cityId) => {
        const data = weatherFixture(cityId)
        return {
          ...data,
          current: { ...data.current, weatherCode: 1234, description: 'Radar' },
          walkingAdviceCode: 'unknown-code',
          walkingAdvice: 'Original advice',
        }
      })
      render(<WeatherWidget cityId={1} cityName="Vilnius" />)

      expect(await screen.findByText('Radar')).toBeInTheDocument()
      expect(screen.getByText(/Original advice/)).toBeInTheDocument()
    })
  })
})
