## Mock API

ThemeTrail uses Mock Service Worker (MSW) to simulate HTTP API communication before the ASP.NET Core backend is implemented.

The frontend performs real `fetch` requests through the service layer.

Current endpoints:

| Method | Endpoint | Description |
| --- | --- | --- |
| GET | /api/themes | Returns all themes with their places |
| GET | /api/themes/:themeId | Returns a theme by its numeric array index |

The current endpoint uses the following numeric indices:

- 0 — Historical Vilnius (history);
- 1 — 20th Century Architecture (architecture);
- 2 — Jewish Heritage (heritage).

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

The mock API introduces a simulated response delay of 400 milliseconds.

MSW is enabled by default in both development and production preview environments.

When the real backend becomes available, mocking can be disabled by setting the following environment variable before building the application:

```text
VITE_USE_MOCK_API=false
```

## API Data Schema

### Theme

| Field | Type | Description |
| --- | --- | --- |
| id | string | Theme identifier |
| title | string | Display title |
| subtitle | string | Short description |
| icon | string | UI icon identifier |
| image | string | Theme image URL |
| intro | string | Detailed route introduction |
| places | Place[] | Ordered collection of route places |

### Place

| Field | Type | Description |
| --- | --- | --- |
| name | string | Landmark name |
| description | string | Landmark description |
| address | string | Physical address |
| image | string | Image URL |
| alt | string | Alternative image description |

The visiting order is determined by the position of each place in the array.

The future PostgreSQL model will store this order explicitly through the RoutePlace entity.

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

The response contains an array of three Theme objects, including their associated places.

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

Returns a single Theme object with the identifier `history` and its four places.

Its structure corresponds to the Theme object shown in the previous example, without the surrounding array.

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

The frontend distinguishes the following HTTP statuses:

| Status | Meaning | Frontend behaviour |
| --- | --- | --- |
| 200 | OK | Display the requested data |
| 401 | Unauthorized | Display an authentication-related error |
| 403 | Forbidden | Display an access-related error |
| 404 | Not Found | Display a route-not-found message |
| 500 | Internal Server Error | Display a server-error message |

Network failures are handled separately from HTTP responses.

The current mock API implements successful responses and 404 responses directly. Other HTTP error statuses can be simulated during automated testing.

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

Open the application in a browser and use Developer Tools.

The following commands can be executed in the browser console after MSW has initialized:

```javascript
fetch('/api/themes').then(response => response.json()).then(console.log)

fetch('/api/themes/0').then(response => response.json()).then(console.log)

fetch('/api/themes/99').then(response => console.log(response.status))
```

Expected results:

- The first request returns all themes.
- The second request returns Historical Vilnius.
- The third request returns HTTP status 404.

MSW runs inside the browser environment. Direct requests from external HTTP clients do not use the browser's mock service worker.