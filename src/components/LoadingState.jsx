function LoadingState({ children }) {
  return (
    <div className="empty-state" role="status" aria-live="polite">
      {children}
    </div>
  )
}

export default LoadingState
