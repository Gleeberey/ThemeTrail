async function apiRequest(url) {
  let response

  try {
    response = await fetch(url)
  } catch {
    const error = new Error('Network request failed')
    error.status = 0
    throw error
  }

  if (!response.ok) {
    let message = 'Request failed'

    try {
      const data = await response.json()

      if (data.message) {
        message = data.message
      }
    } catch {
      // Keep default message when the response has no JSON body.
    }

    const error = new Error(message)
    error.status = response.status

    throw error
  }

  return response.json()
}

export function getThemes() {
  return apiRequest('/api/themes')
}

export function getThemeById(themeId) {
  return apiRequest(`/api/themes/${themeId}`)
}
