import { Link } from 'react-router-dom'

import {
  getErrorMessage,
  getValidationMessages,
  isRetryable,
} from '../utils/errorMessages'

function ErrorState({ error, notFoundMessage, onRetry, backTo }) {
  const fieldErrors = getValidationMessages(error.errors)

  return (
    <div className="empty-state error-state" role="alert">
      <p>{getErrorMessage(error, notFoundMessage)}</p>

      {error.status === 400 && fieldErrors.length > 0 && (
        <ul className="error-list">
          {fieldErrors.map((message) => (
            <li key={message}>{message}</li>
          ))}
        </ul>
      )}

      <div className="error-actions">
        {onRetry && isRetryable(error) && (
          <button type="button" className="hero-button" onClick={onRetry}>
            Повторить
          </button>
        )}

        {backTo && (
          <Link to={backTo.to} className="hero-button">
            {backTo.label}
          </Link>
        )}
      </div>
    </div>
  )
}

export default ErrorState
