import { useCallback, useEffect, useState } from 'react'

/**
 * Fullscreen state of an element. Uses the Fullscreen API when the browser has
 * it (not on iPhone Safari) and otherwise an "expanded" mode: the caller adds
 * a position: fixed style when `expanded` is true. Escape leaves both modes.
 *
 * @param {{ current: HTMLElement | null }} ref
 * @returns {{ active: boolean, expanded: boolean, toggle: () => void }}
 */
export function useFullscreen(ref) {
  const [native, setNative] = useState(false)
  const [expanded, setExpanded] = useState(false)

  useEffect(() => {
    const onChange = () =>
      setNative(
        Boolean(ref.current) && document.fullscreenElement === ref.current,
      )
    document.addEventListener('fullscreenchange', onChange)
    return () => document.removeEventListener('fullscreenchange', onChange)
  }, [ref])

  useEffect(() => {
    if (!expanded) return
    const onKeyDown = (event) => {
      if (event.key === 'Escape') setExpanded(false)
    }
    document.addEventListener('keydown', onKeyDown)
    return () => document.removeEventListener('keydown', onKeyDown)
  }, [expanded])

  const toggle = useCallback(() => {
    const element = ref.current
    if (!element) return

    if (expanded) {
      setExpanded(false)
    } else if (document.fullscreenElement === element) {
      document.exitFullscreen?.()
    } else if (typeof element.requestFullscreen === 'function') {
      // The request can be refused (permissions policy): use the CSS mode then.
      Promise.resolve(element.requestFullscreen()).catch(() =>
        setExpanded(true),
      )
    } else {
      setExpanded(true)
    }
  }, [ref, expanded])

  return { active: native || expanded, expanded, toggle }
}
