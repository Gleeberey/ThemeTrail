# Front-End Architecture

## Overview

ThemeTrail is a Single Page Application for discovering thematic walking routes.

The current prototype focuses on Vilnius. The frontend architecture is designed so that additional cities, themes, routes and places can later be loaded dynamically from a backend API.

The frontend is separated from the data source through a service layer. During the Front-End expertise stage, Mock Service Worker (MSW) provides prototype API responses. The same service layer can later communicate with the ASP.NET Core backend without major changes to React pages and components.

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
    Backend[Future ASP.NET Core API]
    Database[Future PostgreSQL Database]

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

    Service --> MockAPI

    Service -. future .-> Backend
    Backend -. future .-> Database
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
/routes/:id   Route details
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

## Service Layer

Route data access is separated from React pages through:

```text
src/services/routeService.js
```

The route catalogue and route details pages call service functions that perform asynchronous HTTP requests. The current home page is a prototype view; the service-layer boundary applies to the catalogue and route details.

This creates a clear boundary between:

```text
React UI
    ↓
Service Layer
    ↓
HTTP API
```

During the prototype stage the HTTP API is provided by MSW.

Later it will be provided by the ASP.NET Core backend.

## Mock API

ThemeTrail uses Mock Service Worker (MSW) to simulate HTTP API communication before the ASP.NET Core backend is implemented. The frontend performs real `fetch` requests through the service layer.

| Method | Endpoint             | Description                                |
| ------ | -------------------- | ------------------------------------------ |
| GET    | /api/themes          | Returns all themes with their places       |
| GET    | /api/themes/:themeId | Returns a theme by its numeric array index |

The current endpoint uses the following numeric indices:

| Index | Theme identifier | Theme                     |
| ----- | ---------------- | ------------------------- |
| 0     | history          | Historical Vilnius        |
| 1     | architecture     | 20th Century Architecture |
| 2     | heritage         | Jewish Heritage           |

The numeric API index is different from the string identifier stored in the theme object.

Relevant files:

```text
src/services/routeService.js
src/mocks/handlers.js
src/mocks/browser.js
src/data/places.js
src/main.jsx
public/mockServiceWorker.js
```

The mock API introduces a simulated response delay of 400 milliseconds. MSW is enabled by default in both development and production preview environments. The current production preview is a mocked frontend, not a deployed backend.

When the real backend becomes available, mocking can be disabled by setting the following environment variable before building the application:

```text
VITE_USE_MOCK_API=false
```

The real API must also be reachable at the service layer's request URLs (or those URLs must be configured for the backend).

## API Data Schema

### Theme

| Field    | Type    | Description                        |
| -------- | ------- | ---------------------------------- |
| id       | string  | Theme identifier                   |
| title    | string  | Display title                      |
| subtitle | string  | Short description                  |
| icon     | string  | UI icon identifier                 |
| image    | string  | Theme image URL                    |
| intro    | string  | Detailed route introduction        |
| places   | Place[] | Ordered collection of route places |

### Place

| Field       | Type   | Description                   |
| ----------- | ------ | ----------------------------- |
| name        | string | Landmark name                 |
| description | string | Landmark description          |
| address     | string | Physical address              |
| image       | string | Image URL                     |
| alt         | string | Alternative image description |

The visiting order is determined by the position of each place in the array. The planned PostgreSQL model will store this order explicitly through the RoutePlace entity. Planned entities are City, Theme, Route, Place and RoutePlace.

## API Request and Response Examples

### Get all themes

Request:

```http
GET /api/themes
```

Successful response:

```http
HTTP/1.1 200 OK
Content-Type: application/json
```

Abbreviated JSON example showing the first theme and its first place:

```json
[
  {
    "id": "history",
    "title": "Исторический Вильнюс",
    "subtitle": "Сквозь века и улочки Старого города",
    "icon": "history",
    "image": "https://images.unsplash.com/photo-1667743350028-e0a17093d7e4?auto=format&fit=crop&w=700&q=85",
    "intro": "От Кафедральной площади до готических шпилей — познакомьтесь с местами, с которых начиналась история города.",
    "places": [
      {
        "name": "Кафедральный собор",
        "description": "Сердце Вильнюса. Белоснежный собор у подножия Замковой горы хранит историю великих князей Литвы.",
        "address": "Katedros aikštė 1",
        "image": "https://images.unsplash.com/photo-1667743350028-e0a17093d7e4?auto=format&fit=crop&w=700&q=85",
        "alt": "Кафедральная площадь и колокольня Вильнюса"
      }
    ]
  }
]
```

The actual response contains all three themes and all twelve places.

### Get a specific theme

Request:

```http
GET /api/themes/0
```

Response:

```http
HTTP/1.1 200 OK
Content-Type: application/json
```

Returns a single Theme object with the identifier `history` and its four places. Its structure corresponds to the Theme object shown in the previous example, without the surrounding array.

Other valid requests:

```http
GET /api/themes/1
GET /api/themes/2
```

### Route not found

Request:

```http
GET /api/themes/99
```

Response:

```http
HTTP/1.1 404 Not Found
Content-Type: application/json
```

```json
{
  "message": "Route not found"
}
```

### HTTP Error Handling

The route details page distinguishes the following HTTP statuses:

| Status | Meaning               | Frontend behaviour                      |
| ------ | --------------------- | --------------------------------------- |
| 200    | OK                    | Display the requested data              |
| 401    | Unauthorized          | Display an authentication-related error |
| 403    | Forbidden             | Display an access-related error         |
| 404    | Not Found             | Display a route-not-found message       |
| 500    | Internal Server Error | Display a server-error message          |

Network failures are handled separately from HTTP responses. The current mock API implements successful responses and 404 responses directly. Other HTTP error statuses are simulated in automated tests by replacing `fetch`.

### Manual API Verification

Start the application using:

```bash
npm run dev
```

Alternatively, verify the production build using:

```bash
npm run build
npm run preview
```

Open the application in a browser and use Developer Tools. The following commands can be executed in the browser console after MSW has initialized:

```javascript
fetch('/api/themes')
  .then((response) => response.json())
  .then(console.log)
fetch('/api/themes/0')
  .then((response) => response.json())
  .then(console.log)
fetch('/api/themes/99').then((response) => console.log(response.status))
```

Expected results:

- The first request returns all themes.
- The second request returns Historical Vilnius.
- The third request returns HTTP status 404.

MSW runs inside the browser environment. Direct requests from external HTTP clients do not use the browser's mock service worker.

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

It contains:

- controlled form inputs;
- route duration selection;
- start point input;
- validation;
- validation error messages;
- successful submission state.

The route preferences are saved to the global Zustand store.

At the current prototype stage these preferences demonstrate the application state flow. Dynamic route generation based on these parameters is planned for later backend integration.

## Search and Sorting

Route catalogue filtering is implemented through:

```text
src/components/RouteFilters.jsx
src/pages/RoutesPage.jsx
```

The catalogue supports:

- title search;
- description search;
- ascending sorting;
- descending sorting;
- empty search result state.

## Automated Tests

Component tests:

```text
src/components/ThemeSelector.test.jsx
src/components/RoutePlannerForm.test.jsx
src/components/RouteFilters.test.jsx
src/pages/RoutePage.test.jsx
```

The six route details tests exercise the real service layer with mocked `fetch` responses: HTTP 200, 401, 403, 404, 500 and a network failure.

Run the frontend tests using `npx vitest run`.

Verified locally on 3 December 2026:

```text
4 test files passed
11 tests passed
```

End-to-end tests:

```text
e2e/theme-trail.spec.js
```

Current Playwright scenarios:

1. User changes the selected route theme.
2. User configures walking route parameters.

Current result:

```text
2 tests passed
```

Run the browser tests using `npx playwright test`.

ESLint (`npm run lint`) and the production build (`npm run build`) also passed locally on 3 December 2026. The production preview catalogue at `/routes` was manually verified to display all three themes.

Playwright configuration:

```text
playwright.config.js
```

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

The existing service layer isolates React components from the source of the data.

When the backend is introduced, the main change will be replacing mocked API responses with real API requests.

Additional cities, routes and places will then be stored in PostgreSQL instead of being hardcoded in the React application.

## Planned Route Map Integration

After the backend and database integration, ThemeTrail is planned to include a map-based route view.

The map will be able to display:

- route places;
- recommended visiting order;
- geographical position of places;
- route path;
- potentially the user's starting point.

This functionality is intentionally separated from the initial Front-End prototype and will be introduced after the backend data model is available.
