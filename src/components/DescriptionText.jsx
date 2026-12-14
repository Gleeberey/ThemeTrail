import { useTranslation } from 'react-i18next'

/**
 * Description paragraph of catalogue content. When the API could not translate
 * it (contentLocale "ru" while the interface is not Russian) the text stays
 * Russian, is marked as such for screen readers and gets a short note.
 *
 * @param {{ item?: { contentLocale?: string }, text?: string | null,
 *   className?: string }} props
 */
function DescriptionText({ item, text, className }) {
  const { t, i18n } = useTranslation()
  const language = i18n.resolvedLanguage ?? i18n.language
  const untranslated = language !== 'ru' && item?.contentLocale === 'ru'

  return (
    <>
      <p className={className} lang={untranslated ? 'ru' : undefined}>
        {text}
      </p>
      {untranslated && text && (
        <small className="original-language-note">
          {t('common.originalLanguageNote')}
        </small>
      )}
    </>
  )
}

export default DescriptionText
