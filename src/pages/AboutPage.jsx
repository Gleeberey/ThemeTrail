import { useTranslation } from 'react-i18next'

import '../App.css'

function AboutPage() {
  const { t } = useTranslation()

  return (
    <div className="app">
      <main className="container" id="main" tabIndex={-1}>
        <section className="hero">
          <div className="hero-content">
            <span className="eyebrow">
              <i />
              {t('about.eyebrow')}
            </span>

            <h1>{t('about.title')}</h1>

            <p>{t('about.text')}</p>

            <a href="/" className="hero-button">
              {t('about.back')}
            </a>
          </div>
        </section>
      </main>
    </div>
  )
}

export default AboutPage
