/**
 * Maps an API error to a user-facing Russian message.
 * @param {{ status?: number, message?: string }} error
 * @param {string} [notFoundMessage]
 */
export function getErrorMessage(error, notFoundMessage = 'Не найдено.') {
  switch (error?.status) {
    case 400:
      return 'Проверьте введённые данные.'
    case 401:
      return 'Не удалось загрузить данные: требуется авторизация.'
    case 403:
      return 'У вас нет доступа к этим данным.'
    case 404:
      return notFoundMessage
    case 0:
      return 'Не удалось подключиться к серверу. Проверьте соединение.'
    default:
      return error?.status >= 500
        ? 'На сервере произошла ошибка. Попробуйте позже.'
        : 'Не удалось загрузить данные. Попробуйте позже.'
  }
}

/** Whether retrying the request can help (network failure or server error). */
export function isRetryable(error) {
  return error?.status === 0 || error?.status >= 500
}

const FIELD_MESSAGES = {
  cityid: 'Выберите город из списка.',
  preferredthemeids: 'Выберите от 1 до 10 разных тем для рекомендаций.',
  limit: 'Количество маршрутов должно быть от 1 до 20.',
  search: 'Запрос поиска слишком длинный или содержит недопустимые символы.',
  sort: 'Выбран неподдерживаемый порядок сортировки.',
  themeid: 'Выбрана некорректная тема.',
}

/**
 * Converts the `errors` object of a 400 Problem Details response into unique
 * Russian messages. Unknown fields fall back to a generic message.
 * @param {Record<string, string[]>} [errors]
 * @returns {string[]}
 */
export function getValidationMessages(errors = {}) {
  const messages = Object.keys(errors).map(
    (field) =>
      FIELD_MESSAGES[field.toLowerCase()] ?? 'Проверьте введённые данные.',
  )

  return [...new Set(messages)]
}
