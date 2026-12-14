import { useTranslation } from 'react-i18next'

import { LANGUAGES } from '../i18n/languages'

function LanguageSwitch() {
  const { t, i18n } = useTranslation()
  const current = i18n.resolvedLanguage ?? i18n.language

  // A compact pill shows the language code; the native select on top of it
  // keeps keyboard, screen reader and mobile pickers working.
  return (
    <label className="language-switch">
      <span className="visually-hidden">{t('language.label')}</span>
      <span className="language-code" aria-hidden="true">
        {current.toUpperCase()}
      </span>
      <select
        value={current}
        onChange={(event) => i18n.changeLanguage(event.target.value)}
      >
        {LANGUAGES.map((language) => (
          <option
            key={language.code}
            value={language.code}
            lang={language.code}
          >
            {language.label}
          </option>
        ))}
      </select>
    </label>
  )
}

export default LanguageSwitch
