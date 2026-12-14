import { useTranslation } from 'react-i18next'

function Footer() {
  const { t } = useTranslation()

  return (
    <footer className="footer">
      <div className="container footer-inner">
        <span>
          <strong>ThemeTrail</strong>
          <i>·</i>
          {t('footer.project')}
          <i>·</i>
          2026
        </span>

        <span>{t('footer.tagline')}</span>
      </div>
    </footer>
  )
}

export default Footer
