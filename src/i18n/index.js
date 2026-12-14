import i18n from 'i18next'
import { initReactI18next } from 'react-i18next'

import { setContentLanguage } from '../services/apiClient'
import {
  DEFAULT_LANGUAGE,
  detectLanguage,
  LANGUAGE_STORAGE_KEY,
  LANGUAGES,
} from './languages'
import de from './locales/de.json'
import en from './locales/en.json'
import es from './locales/es.json'
import fr from './locales/fr.json'
import it from './locales/it.json'
import lt from './locales/lt.json'
import pl from './locales/pl.json'
import ru from './locales/ru.json'

const resources = Object.fromEntries(
  Object.entries({ ru, en, lt, pl, de, it, fr, es }).map(([code, strings]) => [
    code,
    { translation: strings },
  ]),
)

function readStoredLanguage() {
  try {
    return window.localStorage.getItem(LANGUAGE_STORAGE_KEY)
  } catch {
    return null
  }
}

function applyLanguage(language) {
  setContentLanguage(language)
  document.documentElement.lang = language
  try {
    window.localStorage.setItem(LANGUAGE_STORAGE_KEY, language)
  } catch {
    // Private mode or disabled storage: the choice lasts for this page only.
  }
}

const initialLanguage = detectLanguage({
  stored: readStoredLanguage(),
  browser: typeof navigator === 'undefined' ? [] : (navigator.languages ?? []),
})

i18n.use(initReactI18next).init({
  resources,
  lng: initialLanguage,
  fallbackLng: DEFAULT_LANGUAGE,
  supportedLngs: LANGUAGES.map((language) => language.code),
  interpolation: { escapeValue: false },
  returnNull: false,
})

setContentLanguage(initialLanguage)
document.documentElement.lang = initialLanguage
i18n.on('languageChanged', applyLanguage)

export default i18n
