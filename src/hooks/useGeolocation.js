import { useCallback, useEffect, useRef, useState } from 'react'

const OPTIONS = { enableHighAccuracy: false, timeout: 10000, maximumAge: 60000 }
const ERROR_STATUS = { 1: 'denied', 2: 'unavailable', 3: 'timeout' }

function isSupported() {
  return (
    typeof navigator !== 'undefined' &&
    Boolean(navigator.geolocation) &&
    (typeof window === 'undefined' || window.isSecureContext !== false)
  )
}

/**
 * Browser geolocation on explicit request only. The position stays in memory
 * of this component: it is never stored or sent anywhere.
 */
export function useGeolocation() {
  const [state, setState] = useState({ status: 'idle', position: null })
  const requestRef = useRef(0)

  useEffect(
    () => () => {
      requestRef.current += 1
    },
    [],
  )

  const locate = useCallback(() => {
    const id = ++requestRef.current
    if (!isSupported()) {
      setState({ status: 'unsupported', position: null })
      return
    }
    setState((current) => ({ ...current, status: 'locating' }))
    navigator.geolocation.getCurrentPosition(
      (result) => {
        if (id !== requestRef.current) return
        setState({
          status: 'located',
          position: {
            lat: result.coords.latitude,
            lon: result.coords.longitude,
            accuracy: result.coords.accuracy,
          },
        })
      },
      (error) => {
        if (id !== requestRef.current) return
        setState({
          status: ERROR_STATUS[error?.code] ?? 'unavailable',
          position: null,
        })
      },
      OPTIONS,
    )
  }, [])

  const clear = useCallback(() => {
    requestRef.current += 1
    setState({ status: 'idle', position: null })
  }, [])

  return { status: state.status, position: state.position, locate, clear }
}
