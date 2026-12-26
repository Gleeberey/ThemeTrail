// Offline cache rule for API answers. Workbox copies this function's source
// into the generated service worker, so it must stay self-contained: no
// imports, no outer variables. Only catalogue reads are kept for offline use;
// weather, directions, the walk planner, recommendations and admin calls are
// live features and always go to the network.
export function isOfflineCatalogRequest({ url, sameOrigin }) {
  if (!sameOrigin) return false
  const path = url.pathname
  if (!/^\/api\/(cities|themes|routes|places)(\/|$)/.test(path)) return false
  if (/\/directions$/.test(path)) return false
  if (path === '/api/routes/plan' || path === '/api/routes/recommendations')
    return false
  return true
}
