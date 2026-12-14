import { useEffect, useEffectEvent, useState } from 'react'
import { useTranslation } from 'react-i18next'

import { isAbortError } from '../services/apiClient'

/**
 * Runs an abortable API request whenever `key` changes. A stale request is
 * aborted as soon as the key changes or the component unmounts.
 *
 * @template T
 * @param {string} key Serialized request parameters (identity of the request).
 * @param {(signal: AbortSignal) => Promise<T>} fetcher
 * @returns {{ data: T | null, error: Error | null, isLoading: boolean,
 *   reload: () => void }}
 */
export function useApiQuery(key, fetcher) {
  const [reloadCount, setReloadCount] = useState(0)
  const [result, setResult] = useState({
    requestKey: null,
    data: null,
    error: null,
  })

  // The content comes in the interface language: a new language is a new request.
  const { i18n } = useTranslation()
  const requestKey = `${key}@${i18n.language}#${reloadCount}`
  const run = useEffectEvent((signal) => fetcher(signal))

  useEffect(() => {
    const controller = new AbortController()

    run(controller.signal).then(
      (data) => {
        if (!controller.signal.aborted) {
          setResult({ requestKey, data, error: null })
        }
      },
      (error) => {
        if (!isAbortError(error) && !controller.signal.aborted) {
          setResult({ requestKey, data: null, error })
        }
      },
    )

    return () => controller.abort()
  }, [requestKey])

  const isCurrent = result.requestKey === requestKey

  return {
    data: isCurrent ? result.data : null,
    error: isCurrent ? result.error : null,
    isLoading: !isCurrent,
    reload: () => setReloadCount((count) => count + 1),
  }
}
