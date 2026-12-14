import { useState } from 'react'
import { useTranslation } from 'react-i18next'

import { useCustomRoutesStore } from '../store/customRoutesStore'

/**
 * "My routes": routes saved in this browser. Open, rename, delete (with a
 * confirmation). `cityNames` maps a city id to its display name.
 *
 * @param {{ cityNames: Map<number, string>,
 *   onOpen: (route: object) => void, onMessage: (text: string) => void }} props
 */
function SavedRoutes({ cityNames, onOpen, onMessage }) {
  const { t } = useTranslation()
  const routes = useCustomRoutesStore((state) => state.routes)
  const rename = useCustomRoutesStore((state) => state.rename)
  const remove = useCustomRoutesStore((state) => state.remove)
  const [renaming, setRenaming] = useState(null) // { id, value, error }
  const [deletingId, setDeletingId] = useState(null)

  const submitRename = (event) => {
    event.preventDefault()
    const result = rename(renaming.id, renaming.value)

    if (result.ok) {
      onMessage(t('builder.renamed', { name: result.name }))
      setRenaming(null)
    } else {
      setRenaming({ ...renaming, error: t('builder.nameInvalid') })
    }
  }

  return (
    <section className="builder-saved" aria-labelledby="builder-saved-title">
      <h2 id="builder-saved-title">{t('builder.myRoutes')}</h2>

      {routes.length === 0 ? (
        <p className="builder-hint">{t('builder.myRoutesEmpty')}</p>
      ) : (
        <ul className="builder-saved-list">
          {routes.map((route) => (
            <li key={route.id} className="builder-saved-item">
              {renaming?.id === route.id ? (
                <form className="builder-inline-form" onSubmit={submitRename}>
                  <label htmlFor={`rename-${route.id}`}>
                    {t('builder.renameLabel', { name: route.name })}
                  </label>
                  <div className="builder-field-row">
                    <input
                      id={`rename-${route.id}`}
                      type="text"
                      value={renaming.value}
                      aria-invalid={renaming.error ? 'true' : undefined}
                      aria-describedby={
                        renaming.error ? `rename-error-${route.id}` : undefined
                      }
                      onChange={(event) =>
                        setRenaming({
                          ...renaming,
                          value: event.target.value,
                          error: null,
                        })
                      }
                      autoFocus
                    />
                    <button type="submit" className="builder-button">
                      {t('builder.renameSave')}
                    </button>
                    <button
                      type="button"
                      className="builder-button builder-button-quiet"
                      onClick={() => setRenaming(null)}
                    >
                      {t('builder.cancel')}
                    </button>
                  </div>
                  {renaming.error && (
                    <p
                      id={`rename-error-${route.id}`}
                      className="builder-error"
                      role="alert"
                    >
                      {renaming.error}
                    </p>
                  )}
                </form>
              ) : (
                <>
                  <div className="builder-saved-info">
                    <strong>{route.name}</strong>
                    <span>
                      {cityNames.get(route.cityId) ?? t('builder.unknownCity')}
                      {' · '}
                      {t('common.places', { count: route.placeIds.length })}
                      {' · '}
                      {t(`travelMode.${route.mode}`)}
                    </span>
                  </div>

                  {deletingId === route.id ? (
                    <div
                      className="builder-confirm"
                      role="alertdialog"
                      aria-label={t('builder.deleteConfirm', {
                        name: route.name,
                      })}
                    >
                      <p>{t('builder.deleteConfirm', { name: route.name })}</p>
                      <button
                        type="button"
                        className="builder-button builder-button-danger"
                        onClick={() => {
                          remove(route.id)
                          setDeletingId(null)
                          onMessage(t('builder.deleted', { name: route.name }))
                        }}
                      >
                        {t('builder.delete')}
                      </button>
                      <button
                        type="button"
                        className="builder-button builder-button-quiet"
                        onClick={() => setDeletingId(null)}
                      >
                        {t('builder.cancel')}
                      </button>
                    </div>
                  ) : (
                    <div className="builder-actions">
                      <button
                        type="button"
                        className="builder-button"
                        aria-label={t('builder.openAria', { name: route.name })}
                        onClick={() => onOpen(route)}
                      >
                        {t('builder.open')}
                      </button>
                      <button
                        type="button"
                        className="builder-button builder-button-quiet"
                        aria-label={t('builder.renameAria', {
                          name: route.name,
                        })}
                        onClick={() =>
                          setRenaming({
                            id: route.id,
                            value: route.name,
                            error: null,
                          })
                        }
                      >
                        {t('builder.rename')}
                      </button>
                      <button
                        type="button"
                        className="builder-button builder-button-quiet"
                        aria-label={t('builder.deleteAria', {
                          name: route.name,
                        })}
                        onClick={() => setDeletingId(route.id)}
                      >
                        {t('builder.delete')}
                      </button>
                    </div>
                  )}
                </>
              )}
            </li>
          ))}
        </ul>
      )}
    </section>
  )
}

export default SavedRoutes
