import { useState } from 'react'
import { useTranslation } from 'react-i18next'

/**
 * Shares a link: the native share sheet when `useNativeShare` is set and the
 * browser has one, otherwise the link is copied; when the clipboard is not
 * available a read-only field with the link is shown.
 */
function ShareControl({
  url,
  title,
  label,
  className = 'action-button',
  useNativeShare = true,
  disabled = false,
  onStatus,
}) {
  const { t } = useTranslation()
  const [copied, setCopied] = useState(false)
  const [showLink, setShowLink] = useState(false)

  const report = (message) => {
    setCopied(Boolean(message))
    onStatus?.(message)
  }

  const copy = async () => {
    try {
      await navigator.clipboard.writeText(url)
      setShowLink(false)
      report(t('share.copied'))
    } catch {
      // No clipboard access (insecure context, permissions): show the link.
      setShowLink(true)
      report('')
    }
  }

  const handleClick = async () => {
    if (useNativeShare && typeof navigator.share === 'function') {
      try {
        await navigator.share({ title, url })
        return
      } catch (error) {
        // The user closed the share sheet: nothing more to do.
        if (error?.name === 'AbortError') return
      }
    }
    await copy()
  }

  return (
    <>
      <button
        type="button"
        className={className}
        disabled={disabled}
        onClick={handleClick}
      >
        {label ?? t('share.button')}
      </button>
      {!onStatus && (
        <span className="share-status" role="status">
          {copied ? t('share.copied') : ''}
        </span>
      )}
      {showLink && !disabled && (
        <div className="builder-link-fallback share-fallback">
          <label htmlFor="share-link" className="builder-label">
            {t('share.copyFallback')}
          </label>
          <input
            id="share-link"
            type="text"
            className="builder-input"
            readOnly
            value={url}
            onFocus={(event) => event.target.select()}
          />
        </div>
      )}
    </>
  )
}

export default ShareControl
