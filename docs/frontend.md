# Front-End Architecture

## Overview

ThemeTrail is a Single Page Application for discovering thematic walking routes.

The pilot data set covers Vilnius, but cities, themes, routes and places are loaded dynamically from the ASP.NET Core API (`/api/cities`, `/api/themes`, `/api/routes`, `/api/routes/{id}`, `POST /api/routes/recommendations`).

The frontend is separated from the data source through an API layer (client, service functions, query hook). By default the app talks to the real backend; Mock Service Worker (MSW) is an opt-in replacement used for backend-free demos, unit tests and the default Playwright run.

## Architecture

```mermaid
flowchart TD
    User[User]
    Router[React Router]

    Home[HomePage]
    Routes[RoutesPage]
    Route[RoutePage]
    About[AboutPage]

    Components[Reusable Components]
    Store[Zustand Global Store]
    Service[Route Service]
    MockAPI[MSW Mock API]
    Backend[ASP.NET Core API]
    Database[PostgreSQL Database]

    User --> Router

    Router --> Home
    Router --> Routes
    Router --> Route
    Router --> About

    Home --> Components
    Routes --> Components
    Route --> Components
    About --> Components

    Home --> Store
    Routes --> Store

    Routes --> Service
    Route --> Service

    Service --> Backend
    Service -. VITE_USE_MOCK_API=true .-> MockAPI
    Backend --> Database
```

## User Flow

```mermaid
flowchart TD
    Start[Open ThemeTrail]
    Home[Home Page]
    SelectTheme[Select Route Theme]
    Planner[Configure Walking Preferences]
    Catalogue[Open Route Catalogue]
    Search[Search and Sort Routes]
    Details[Open Route Details]
    Result[View Ordered Route Places]

    Start --> Home
    Home --> SelectTheme
    SelectTheme --> Planner
    Planner --> Catalogue
    Home --> Catalogue
    Catalogue --> Search
    Search --> Details
    Details --> Result

    Search --> Catalogue
    Details --> Catalogue
```

The main user flow is:

1. The user opens ThemeTrail.
2. The user selects a thematic route.
3. Walking preferences such as the start point and duration can be configured and saved. They do not yet change the fixed route or its visiting order.
4. The user opens the route catalogue.
5. Routes can be searched and sorted.
6. The user opens a route details page.
7. Route places are displayed in their recommended visiting order.

## Routing

ThemeTrail uses React Router to provide client-side navigation without full page reloads.

Main routes:

```text
/             Home page
/routes       Route catalogue
/routes/:routeId   Route details (numeric API route id)
/about        About page
```

Relevant files:

```text
src/App.jsx
src/main.jsx
src/pages/HomePage.jsx
src/pages/RoutesPage.jsx
src/pages/RoutePage.jsx
src/pages/AboutPage.jsx
```

## Component-Based Architecture

Reusable interface elements are stored in:

```text
src/components/
```

Main reusable components include:

```text
Header
Footer
ThemeSelector
PlaceCard
RoutePlannerForm
RouteFilters
ErrorBoundary
```

Pages are responsible for page-level state and orchestration, while reusable components are responsible for smaller UI elements and user interactions.

## State Management

ThemeTrail uses Zustand for global route preferences.

Relevant file:

```text
src/store/routePreferencesStore.js
```

Global state includes:

- selected route theme;
- selected city;
- walking duration;
- start point.

Local React state is used for state that belongs only to a particular page or component, including:

- loading;
- request errors;
- validation;
- search;
- sorting;
- form submission state.

## Technology Choices

### React

React was selected because ThemeTrail is an interactive Single Page Application with reusable interface elements and multiple stateful views.

Its component model allows route cards, selectors, forms and layout elements to be reused across pages.

### Vite

Vite is used as the development and production build tool.

It provides a fast local development environment and a simple production build process.

### React Router

React Router provides client-side navigation between the Home, Routes, Route Details and About pages without reloading the application.

### Zustand

Zustand is used for the small amount of global application state required by ThemeTrail.

It was selected instead of a larger state-management solution because the current global state is limited to route preferences and does not require the additional complexity of a larger framework.

### Mock Service Worker

MSW is used during the Front-End prototype stage to simulate HTTP API communication.

This allows React components to work with asynchronous HTTP requests before the ASP.NET Core backend is implemented.

The mocked API can later be replaced by the real backend while keeping the frontend service layer largely unchanged.

### Vitest and React Testing Library

Vitest and React Testing Library are used for component-level automated tests.

They verify important frontend behaviour such as theme selection, filtering and route planner validation.

### Playwright

Playwright is used for browser-level end-to-end testing.

It verifies complete user flows in a real browser environment.

## API Layer

```text
React pages/components
    ↓  useApiQuery(key, fetcher)        src/hooks/useApiQuery.js
Service functions                        src/services/routeService.js
    ↓
apiRequest / ApiError                    src/services/apiClient.js
    ↓  fetch
ASP.NET Core API   (or MSW handlers in mock mode)
```

- `apiClient.js` performs JSON requests against `VITE_API_BASE_URL` (empty = same origin). Every failure becomes an `ApiError` with `status` (`0` for network failures), `message`, `errors` (validation errors by field), `traceId` and `correlationId`, parsed from the `application/problem+json` body described in `docs/backend.md` section 9. Aborted requests reject with the native `AbortError`, which is never reported as an error. Unknown extra fields in responses are ignored, so new API fields (coordinates, image attribution, source URL, more cities) do not break the UI.
- `routeService.js` exposes `getCities`, `getThemes`, `getRoutes({ cityId, themeId, search, sort })`, `getRoute(id)` and `getRecommendations({ cityId, preferredThemeIds, limit })`; each accepts an `AbortSignal`.
- `useApiQuery` runs a request per key, aborts the stale request when the key changes or the component unmounts, ignores stale results and offers `reload()`.
- `src/utils/errorMessages.js` maps statuses and 400 validation fields to Russian messages (`ErrorState` shows them; raw English API messages are not shown). 404 uses a page-specific message, 5xx and network failures offer a retry button.
- The selected city (`cityId`) and the city list live in the Zustand store (`routePreferencesStore.js`); the header `CitySelect` loads them.

Pages:

- `RoutesPage` (`/routes`): theme filter, debounced (300 ms) title search and sort (`id`, `title`, `title-desc`) are synced to the URL (`?theme=&q=&sort=`) and sent to `GET /api/routes`.
- `RoutePage` (`/routes/:routeId`): `GET /api/routes/{id}`, places ordered by `visitOrder`, loading / error / not-found states, accessible place dialog.
- `RoutePlannerForm` (home page): the start point is a catalogue place, the browser position (requested only on the "Determine my location" click) or a point clicked on a small map (`StartPointMap`). With a theme and 60–180 minutes it sends `POST /api/routes/plan` with `{ cityId, themeId, start: { latitude, longitude }, durationMinutes }`. `PlannedWalk` shows walking time, total time and the budget separately, notices (approximate times, spare time, unused places), the ordered stops starting from the start point, the map, "Open in builder", sharing and GPX. The start point is not added to the builder or share link. Problem Details with `reason` (`start-too-far`, `budget-too-short`, `no-places`) are shown as messages next to the form.

## API Data and Error Handling

Response shapes (City, Theme, Route with ordered `places`, Recommendation `{ preferenceRank, route }`) are the DTOs of `docs/backend.md` section 6 and are documented as JSDoc typedefs in `routeService.js`. Fields are read tolerantly: missing optional fields (`imageUrl`, `latitude`, ...) are handled and unknown fields are ignored.

| Status / failure | Frontend behaviour                                         |
| ---------------- | ---------------------------------------------------------- |
| 400              | "Проверьте введённые данные." plus Russian per-field hints |
| 401 / 403        | Authorization / access message                             |
| 404              | Page-specific not-found message and a link back            |
| 5xx              | Server-error message with a retry button                   |
| Network (0)      | Connection message with a retry button                     |

## Environment Variables and Run Modes

| Variable            | Default                  | Purpose                                                                 |
| ------------------- | ------------------------ | ----------------------------------------------------------------------- |
| `VITE_API_BASE_URL` | empty (same origin)      | API origin for a deployed frontend                                      |
| `VITE_USE_MOCK_API` | `false`                  | `true` starts MSW in the browser (no backend needed)                    |
| `API_PROXY_TARGET`  | `https://localhost:7025` | Target of the Vite dev proxy for `/api` and `/health` (build-time tool) |
| `E2E_REAL_API`      | unset                    | `1` adds the `real-api` Playwright project                              |

See `.env.example`. In development the Vite server proxies `/api` and `/health` to the backend; certificate verification is disabled for this dev proxy only because the local ASP.NET Core development certificate is self-signed.

**Real mode** (default): start the API (`dotnet run --project backend/ThemeTrail.Api/ThemeTrail.Api.csproj --launch-profile https`), then `npm run dev`.

**Mock mode**: `VITE_USE_MOCK_API=true npm run dev` (PowerShell: `$env:VITE_USE_MOCK_API='true'; npm run dev`). Handlers and fixtures in `src/mocks/` follow the real contract (DTO shapes, Problem Details, `POST /api/routes/recommendations`, sort values) and are built from the prototype content. The mock code is a dynamically imported chunk that is only emitted when `VITE_USE_MOCK_API=true`; `vite build` without it contains no MSW code and the build removes `mockServiceWorker.js` from `dist/` (verified by searching `dist/` for `setupWorker` and `mockServiceWorker`).

## Installable App and Offline Reading

- **Plugin:** `vite-plugin-pwa` (Workbox `generateSW`) in `vite.config.js`. It writes `manifest.webmanifest`
  (name, colours, 192, 512 and maskable icons), `sw.js` and `registerSW.js`. The worker updates itself
  (`autoUpdate`, `skipWaiting`, `clientsClaim`) and deletes outdated caches.
- **What is cached:**
  - the app shell (HTML, JS, CSS, icons) is precached; every app route falls back to `index.html`;
  - catalogue answers (`/api/cities`, `/api/themes`, `/api/routes…`, `/api/places…`) are cached network-first
    with a 5 s timeout, 300 entries, 14 days. The rule is `src/pwa/cacheRules.js`; it is self-contained because
    Workbox copies its source into the worker;
  - Commons photos (150 entries, 30 days) and OpenStreetMap tiles that were on screen (400 entries, 7 days) are
    cached cache-first. Tiles are never prefetched.
- **Never cached:** weather, directions, the walk planner, recommendations, admin calls and `/health`.
- **Offline notice:** `OfflineNotice` follows the browser's `online` and `offline` events and explains what
  still works.
- **Disabled with mocks:** the worker is off in `npm run dev` and in mock builds, because MSW uses its own worker
  on the same scope.
- **Kill switch:** a build with `PWA_SELF_DESTROY=true` ships a worker that unregisters itself and clears its
  caches on every device.
- **Server headers:** Caddy sends `Cache-Control: no-cache` for everything outside `/assets/`, so installed apps
  see a new release at once, and serves the manifest as `application/manifest+json`. The CI smoke test checks
  both.

## Loading and Error States

The route catalogue and route details pages contain explicit UI states for asynchronous operations.

These include:

- loading state;
- request error state;
- empty result state;
- search-empty state;
- route-not-found state.

The application also includes global rendering-error handling through a React Error Boundary.

Relevant file:

```text
src/components/ErrorBoundary.jsx
```

If an unexpected React rendering error occurs, the Error Boundary displays a fallback interface instead of leaving the application in a broken state.

The fallback interface allows the user to reload the application.

HTTP request errors are handled separately from rendering errors.

The implemented and automatically tested route details HTTP behaviour is:

```text
404 → Route not found
401 → Unauthorized / authentication error
403 → Forbidden / access error
500 → Server error
```

## Forms and Validation

The walking route configuration form is implemented in:

```text
src/components/RoutePlannerForm.jsx
```

It contains controlled inputs (start point kind and value, theme, duration), client-side validation (a start point is required), and the planning request with loading, error and result states. Messages are translated into all 8 interface languages. The start point is kept in the Zustand store for the current session only and is reset when the city changes.

## Search and Sorting

Catalogue filtering is implemented through `src/components/RouteFilters.jsx` and `src/pages/RoutesPage.jsx`. Search, theme and sort are executed by the API (search covers title, subtitle, description and place names; sort is `id`, `title` or `title-desc`), kept in the URL, and an empty result shows a search-empty state.

## Automated Tests

### Vitest (unit and component)

`vitest.config.js` uses jsdom and `src/test/setup.js`, which starts the MSW Node server (`src/mocks/server.js`, real-contract handlers) with `onUnhandledRequest: 'error'`, resets handlers and the Zustand store after each test.

```text
src/services/apiClient.test.js            Problem Details parsing, network error, abort, extra fields
src/hooks/useApiQuery.test.jsx            loading, error + reload, stale-request abort, unmount abort
src/pages/RoutesPage.test.jsx             filter / debounced search / sort -> request and URL, 400 and 500 states
src/pages/RoutePage.test.jsx              route by routeId, visit order, 401/403/404/500, retry, network error
src/components/RoutePlannerForm.test.jsx  validation, POST body, results, empty, loading, 400, 500 + retry, network
src/components/RouteFilters.test.jsx      search and the API sort values
src/components/ThemeSelector.test.jsx     theme selection
```

Run: `npx vitest run`. Verified locally on 7 December 2026:

```text
Test Files  7 passed (7)
     Tests  41 passed (41)
```

### Playwright (end to end)

`playwright.config.js` defines two projects:

- `chromium` (default): starts the dev server on port 5173 with `VITE_USE_MOCK_API=true`, so it needs no backend and runs in CI. Specs: `e2e/theme-trail.spec.js` (theme switch, planner parameters, catalogue search/sort in the URL, route by id and not-found, planner recommendations request and result).
- `real-api` (opt-in, `E2E_REAL_API=1`): starts a second dev server on port 5174 proxying to the running API and runs `e2e/*.real.spec.js` (cities, catalogue, search, route page, not-found, recommendations).

```powershell
npx playwright test                          # mock mode, 5 tests
$env:E2E_REAL_API='1'; npx playwright test   # mock + real API (API must be running), 9 tests
```

Verified locally on 7 December 2026: default run `5 passed`; with `E2E_REAL_API=1` and the API running on https://localhost:7025, `9 passed`. On CI (`CI` set) existing servers are not reused and failed tests are retried once.

### Static checks

`npx eslint .` and `npx prettier --check .` are clean (generated output such as `dist/`, `coverage/`, `test-results/`, `playwright-report/` and `backend/**/TestResults` is ignored); `npx vite build` succeeds; `npm audit --omit=dev` reports 0 vulnerabilities.

## Future Backend Integration

The planned production architecture is:

```text
React Frontend
      ↓
Frontend Service Layer
      ↓
ASP.NET Core Web API
      ↓
Entity Framework Core
      ↓
PostgreSQL
```

The backend is integrated: catalogue, route details, cities, themes and recommendations come from the API. The home page theme selector still uses the static prototype content in `src/data/places.js`; it is only used to choose the preferred theme for recommendations (matched to API themes by slug).

## Planned Route Map Integration

After the backend and database integration, ThemeTrail is planned to include a map-based route view.

The map will be able to display:

- route places;
- recommended visiting order;
- geographical position of places;
- route path;
- potentially the user's starting point.

This functionality is intentionally separated from the initial Front-End prototype and will be introduced after the backend data model is available.
