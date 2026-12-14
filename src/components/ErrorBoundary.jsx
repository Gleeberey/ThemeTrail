import { Component } from 'react'

import i18n from '../i18n'

class ErrorBoundary extends Component {
  constructor(props) {
    super(props)

    this.state = {
      hasError: false,
    }
  }

  static getDerivedStateFromError() {
    return {
      hasError: true,
    }
  }

  componentDidCatch(error, errorInfo) {
    console.error('ThemeTrail application error:', error, errorInfo)
  }

  handleReload = () => {
    window.location.reload()
  }

  render() {
    if (this.state.hasError) {
      // A class component cannot use hooks; the fallback reads the current language directly.
      const t = i18n.t.bind(i18n)

      return (
        <div className="app-error">
          <div className="app-error-card">
            <span className="route-label">THEMETRAIL</span>

            <h1>{t('errorBoundary.title')}</h1>

            <p>{t('errorBoundary.message')}</p>

            <button
              type="button"
              className="hero-button"
              onClick={this.handleReload}
            >
              {t('errorBoundary.reload')}
            </button>
          </div>
        </div>
      )
    }

    return this.props.children
  }
}

export default ErrorBoundary
