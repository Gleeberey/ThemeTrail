import { useTranslation } from 'react-i18next'

/**
 * Author, license and source of an image. Required by CC BY / CC BY-SA, so it
 * is rendered next to every image that carries attribution data.
 */
function ImageAttribution({ attribution, className = 'image-attribution' }) {
  const { t } = useTranslation()

  if (!attribution) return null

  const { author, license, licenseUrl, sourceUrl } = attribution

  return (
    <small className={className}>
      {t('common.photo', { author: author || t('common.authorUnknown') })}
      {license && (
        <>
          {', '}
          {licenseUrl ? (
            <a href={licenseUrl} target="_blank" rel="noopener noreferrer">
              {license}
            </a>
          ) : (
            license
          )}
        </>
      )}
      {sourceUrl && (
        <>
          {' · '}
          <a href={sourceUrl} target="_blank" rel="noopener noreferrer">
            {t('common.photoSource')}
          </a>
        </>
      )}
    </small>
  )
}

export default ImageAttribution
