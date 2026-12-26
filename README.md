# ThemeTrail

ThemeTrail is a web application for discovering thematic walking routes in European cities. A user picks a
city and a theme (history, architecture, heritage, …) and gets a route with places in visiting order,
descriptions, licensed photographs, an interactive map and a real pedestrian path along the streets.

The project is the diploma project of Hleb Hramiaka at the European Humanities University (EHU).

**Live site: https://themetrail.duckdns.org**

## Current Status

| Area | Status |
| --- | --- |
| Catalogue | 30 European cities, 85 thematic routes, 418 curated places, 235.0 km of precomputed walking paths |
| Weather | Current conditions and hourly forecast per city from Open-Meteo, cached in Redis for 15 minutes |
| Languages | Interface and catalogue in 8 languages: Russian (original), English, Lithuanian, Polish, German, Italian, French, Spanish |
| Travel modes | Walking, cycling and driving directions on demand (FOSSGIS OSRM foot, bike and car profiles), cached in Redis for 24 hours |
| Frontend | React SPA connected to the real REST API (the mock API is opt-in for development and tests only) |
| Backend | ASP.NET Core (.NET 10) REST API, EF Core 10, PostgreSQL 17, Redis cache, RabbitMQ messaging |
| Microservices | API + Catalog Enrichment Service, communicating asynchronously through RabbitMQ |
| Observability | OpenTelemetry → Prometheus, Tempo, Loki, Grafana; Alertmanager with 11 alert rules |
| Automated tests | 790 backend tests (unit + Testcontainers integration), 296 Vitest tests, 39 Playwright tests, Postman suite, k6 load test |
| Code coverage | Backend: 95.8 % lines, 90.0 % branches · Frontend: 96.8 % lines, 90.5 % branches (CI gate: 80 %) |
| CI/CD | GitHub Actions: quality gates, CodeQL, four container images, Compose smoke test, automatic deployment from `main` |
| Production deployment | **Live** at https://themetrail.duckdns.org (HTTPS). Every push to `main` deploys automatically after the checks pass |

Test figures come from the CI run of December 26, 2026 (see [Software Testing](#software-testing)).

## Implemented Features

- City and theme selection, route catalogue with search and sorting, route details page.
- Home page that follows the selected city: its description, licensed photo, themes, routes and places.
- Weather widget on the home page and next to the route map: current conditions, hourly forecast and a
  walking hint, in the city's own time zone.
- Interactive map (Leaflet + OpenStreetMap) with numbered markers in visiting order, popups, list ↔ map
  synchronisation and real walking paths.
- Language switch in the header (8 languages). The choice is remembered, and the first visit follows the browser
  language. Interface texts, numbers, distances, durations and times are localised. Catalogue content (themes,
  cities, routes, place names and descriptions) is served by the API in the chosen language.
- Travel mode switch on the route page (walking, cycling, driving): the route, distance, time and the leg
  to the next stop are recomputed for the chosen mode; places that a bike or car cannot reach are marked
  "finish on foot". The mode is kept in the URL (`?mode=driving`).
- "Show my location" on route pages (nearest stop with its straight-line distance) and "Nearest city" on the home
  page. The position is requested only on an explicit action and is used only in the browser.
- Walk planner on the home page (`POST /api/routes/plan`): choose a start point (a catalogue place, "my location"
  on an explicit click, or a point clicked on the map), a theme and 60 to 180 minutes. The API picks places of
  that theme in the city and orders them: nearest unvisited place while the time allows, then 2-opt, at most
  6 places, deterministic. The total is walking time plus 10 minutes per place; walking time, total and the
  budget are shown separately, and the result exceeds the budget by at most 10 minutes. The order is chosen on
  times estimated from coordinates (straight line ×1.3 at 80 m/min); walking times and the line then come from
  one FOSSGIS OSRM foot route (if it is unavailable, the estimate is shown and marked approximate). A start too
  far from the city, a budget too short or a theme without places get a clear message, and a lot of spare time
  or unused places get a suggestion. The result opens in the builder, can be shared and exported as GPX; the
  start point is not part of the link. The start coordinates are sent only in the request body, to the
  ThemeTrail API and from there to the public FOSSGIS OSRM service that builds the walking route. ThemeTrail
  does not store them, log them, trace them or use them in cache keys.
- Favourite routes kept in the browser (localStorage), with a /favorites page and an "Only favorites" filter.
- Installable app with offline reading (PWA, `vite-plugin-pwa` / Workbox). It can be added to the home screen
  and opens in its own window. Without a connection the app still opens, and pages and routes opened before stay
  readable: catalogue answers are cached network-first for 14 days, Commons photos and the map tiles that were on
  screen are cached too (no tile prefetching, as the OSM tile policy asks). Weather, directions, the walk planner
  and admin calls are never cached. A notice tells the user when they are offline. New releases reach installed
  apps automatically; building with `PWA_SELF_DESTROY=true` ships a worker that removes itself and its caches
  (kill switch).
- Custom route builder (/builder): pick 2 to 12 places of a city, order them, see the computed route for the chosen
  travel mode, share the link and save routes in the browser. Backed by `GET /api/places/directions?ids=&mode=`.
- Full-screen maps, distance and duration filters in the catalogue, sharing (Web Share API or copied link) and
  GPX 1.1 export with the stops as waypoints and only a computed or stored path as the track.
- Route recommendations (`POST /api/routes/recommendations`): the city's ready-made routes ranked by the order of
  the preferred themes.
- Place cards with photographs from Wikimedia Commons, each with author, licence and source link, and the date the
  place's data was last checked against its sources (the importer's real fetch time; nothing is shown if unknown).
- Loading, empty and error states; a global error boundary; accessible markup (WCAG 2.1 AA checks with axe-core).
- Responsive layout for phone, tablet and desktop.
- Operator endpoint that refreshes a city's catalogue asynchronously through the enrichment service.

## Technology Stack

| Area | Technologies |
| --- | --- |
| Frontend | React 19, Vite, React Router, Zustand, Leaflet / react-leaflet, CSS |
| Backend | C#, ASP.NET Core Web API (.NET 10), EF Core 10 (Database First), Npgsql, OpenAPI + Scalar |
| Data | PostgreSQL 17, SQL / PL/pgSQL; Wikidata, Wikimedia Commons, OpenStreetMap, FOSSGIS OSRM (routes and the walk planner); Open-Meteo (weather) |
| Messaging and caching | RabbitMQ 4.4, Redis 7.4 |
| Observability | OpenTelemetry, Prometheus, Grafana, Loki, Tempo, Alertmanager, node-exporter |
| Containers | Docker, Docker Compose, Caddy (web server and reverse proxy) |
| Testing | xUnit, NSubstitute, Testcontainers, Coverlet, ReportGenerator, Vitest, React Testing Library, Playwright, axe-core, Postman/Newman, k6 |
| CI/CD and quality | GitHub Actions, GitHub Container Registry, CodeQL, ESLint, Prettier, `dotnet format` |

## System Architecture

```mermaid
flowchart LR
    B[Browser] -->|HTTP/HTTPS| C[Caddy<br/>SPA + reverse proxy]
    C -->|/api| A[ThemeTrail API<br/>ASP.NET Core]
    A -->|EF Core| P[(PostgreSQL)]
    A <-->|read-through cache| R[(Redis)]
    A -->|CatalogRefreshRequested| Q[[RabbitMQ]]
    Q --> E[Enrichment Service]
    E -->|CatalogUpdated| Q
    Q -->|invalidate city cache| A
    E -->|import, importer role| P
    E -.->|fetch| X[Wikidata · Commons · OSRM]
    A & E -.->|OTLP| O[OpenTelemetry Collector]
    O --> M[Prometheus · Tempo · Loki] --> G[Grafana]
    M --> AM[Alertmanager]
```

Only the web container is published. PostgreSQL, Redis, RabbitMQ and the API stay on internal Docker networks.

## Supported Cities

| Region | Cities |
| --- | --- |
| Baltic and Nordic | Vilnius, Riga, Tallinn, Helsinki, Stockholm, Oslo, Copenhagen |
| Central Europe | Warsaw, Kraków, Białystok, Berlin, Hamburg, Munich, Prague, Vienna, Budapest, Zurich |
| Western Europe | Paris, Brussels, Amsterdam |
| Southern Europe | Rome, Milan, Florence, Venice, Sanremo, Barcelona, Madrid, Lisbon, Porto, Athens |

Every city has a history route; 25 cities also have an architecture and a heritage route. The heritage theme
is omitted for Madrid, Sanremo, Helsinki, Zurich and Athens, where fewer than three verifiable places exist
within walking distance. Each city carries a description, centre coordinates and a licensed Commons photo.

The catalogue is curated in [`data/curation/routes.json`](data/curation/routes.json) and enriched by the data
importer (Wikidata labels and coordinates, Commons photos and licences, OSRM walking paths). The import is
idempotent: a second run changes nothing, and adding a city does not touch the existing ones.

## Database

PostgreSQL 17 schema in third normal form: `cities` (with a city profile: description, coordinates, photo
and its attribution, added by migration 005), `themes`, `routes`, `places` (including image licence and source
columns), `route_places`, `processed_message` for idempotent message handling, and the translation tables
`city_translations`, `theme_translations`, `route_translations` and `place_translations` (migration 006), and
`places.data_checked_at`, the time the importer fetched a place's data (migration 007). The database has primary and foreign
keys, UNIQUE and CHECK constraints, indexes, integrity triggers, views and an administrative procedure.

Two least-privilege roles are used: `themetrail_app` for the API (read access) and `themetrail_importer` for
imports (no DDL; DELETE only on the translation tables). The initial scripts are in [`database/`](database). Versioned migrations with
their own SQL tests are in [`database/migrations/`](database/migrations).

Details: [database documentation](docs/database.md).

## Backend

Layered ASP.NET Core API (controllers → services → EF Core) in [`backend/ThemeTrail.Api`](backend/ThemeTrail.Api).

| Endpoint | Purpose |
| --- | --- |
| `GET /api/cities` | Cities in the catalogue |
| `GET /api/themes`, `GET /api/themes/{slug}` | Themes |
| `GET /api/routes`, `GET /api/routes/{id}` | Routes (filter by `cityId`, `themeId`, `search`, `sort`); route details with places and walking path |
| `GET /api/places`, `GET /api/places/{id}` | Places |
| `POST /api/routes/recommendations` | Ready-made routes of a city ranked by the preferred themes |
| `POST /api/routes/plan` | Walk from a start point within 60–180 minutes; 404/422 Problem Details with `reason` `no-places`, `start-too-far` or `budget-too-short` |
| `GET /api/weather?cityId=` | Current weather and hourly forecast of a city (Open-Meteo, cached) |
| `GET /api/places/directions?ids=&mode=` | Route through 2 to 12 places of one city in the given order (FOSSGIS OSRM, cached) |
| `GET /api/routes/{id}/directions?mode=` | Route through the stops for `walking` (default), `cycling` or `driving` (FOSSGIS OSRM, cached) |
| `POST /api/admin/catalog/{cityId}/refresh` | Asynchronous catalogue refresh (requires `X-Admin-Key`, rate-limited) |
| `GET /health/live`, `GET /health/ready` | Liveness and readiness |

Every catalogue endpoint accepts `?lang=` (`ru` by default, or `en`, `lt`, `pl`, `de`, `it`, `fr`, `es`); other
values return 400. See [Multilingual Support](#multilingual-support).

Cross-cutting concerns:

- RFC 9457 Problem Details for every error, including a correlation id.
- Validation of all inputs.
- JSON structured logs with `X-Correlation-Id`.
- Security headers, a request body size limit and HSTS.
- Admin access through ASP.NET Core authentication and authorization.
- CORS.
- OpenAPI with the Scalar UI (Development).

Details: [backend documentation](docs/backend.md).

## Frontend

React SPA in [`src/`](src) with the pages `/`, `/routes`, `/routes/:routeId` and `/about`.

- [`src/services/apiClient.js`](src/services/apiClient.js) talks to the real API. It is configured with
  `VITE_API_BASE_URL`; an empty value means the same origin, for example behind Caddy.
- Mock Service Worker is loaded only when `VITE_USE_MOCK_API=true`. Production builds do not include it.

Details: [frontend documentation](docs/frontend.md).

## Multilingual Support

- **Interface:** react-i18next with one file per language in [`src/i18n/locales/`](src/i18n/locales). A test checks
  that every language has the same keys, no empty texts and the same placeholders. Plural forms follow each
  language's rules (for example Russian, Lithuanian and Polish "few"/"many").
- **Content:** Russian stays in the main tables and is the fallback for every text. Translations live in
  separate tables, one row per entity and language. Each text records its source:
  - `wikidata`: names of cities and places are Wikidata labels (CC0), fetched by `ThemeTrail.DataImporter labels`.
  - `ai-assisted`: themes, city descriptions, routes and place descriptions were translated from the Russian
    originals with the help of an AI tool. They are not yet proofread by native speakers.
  - `curated`: reserved for texts written or checked by a person.
- **Fallbacks:** a text without a translation is served in Russian, and the API marks it with
  `contentLocale: "ru"`. The site then shows a note and sets `lang="ru"` on it for screen readers. A place
  without a name in the requested language uses its English Wikidata label, and only then the Russian name.
- **Import:** translation files are in [`data/translations/`](data/translations), and the labels are in
  `data/enriched/labels.json`. `validate` checks them against the catalogue and prints completeness per
  language. `import` upserts them in one transaction and removes translations that disappeared; a second run
  changes nothing.
- **Cache:** every cached catalogue entry is stored per language.

| Language | Themes | Routes | Place descriptions | Place names (Wikidata) |
| --- | --- | --- | --- | --- |
| en | 3/3 | 85/85 | 418/418 | 417/418 |
| de | 3/3 | 85/85 | 418/418 | 385/418 |
| fr | 3/3 | 85/85 | 418/418 | 381/418 |
| it | 3/3 | 85/85 | 418/418 | 349/418 |
| es | 3/3 | 85/85 | 418/418 | 349/418 |
| pl | 3/3 | 85/85 | 418/418 | 327/418 |
| lt | 3/3 | 85/85 | 418/418 | 121/418 |

## Interactive Maps

The route page shows a Leaflet map with OpenStreetMap tiles:

- Numbered, labelled markers in visiting order.
- Popups with place details, kept in sync with the place list.
- The walking path of the route.

Walking paths are computed once during import with the FOSSGIS OSRM foot profile and stored in the database.
The travel mode switch asks the API for directions of the chosen mode, which uses the matching FOSSGIS
server and profile (`routed-foot`, `routed-bike`, `routed-car`):

- **Respecting the provider:** one request per second per API instance (a shared gate), a valid User-Agent,
  visible attribution and a 24-hour Redis cache per route and mode, so repeated views cause no new requests.
- **Failures:** an 8-second timeout. When the provider is unavailable, walking falls back to the stored path,
  and cycling and driving show only the stops with an explanation. A straight line is never drawn for them.
- **Places without access:** when the nearest point of the bike or car network is more than 50 m from a
  place (for example in a pedestrian zone), the stop is marked "finish on foot". The map shows a dashed
  straight link from that access point. The access point comes from the routing data; no parking or traffic
  information is invented.
- **Durations** are the routing profile's estimates and do not include live traffic.

A route without a computed path and without directions is drawn as a dashed line labelled as approximate.

Map data © OpenStreetMap contributors (ODbL). Photographs are from Wikimedia Commons, with individual licences
shown in the UI. Place data comes from Wikidata (CC0).

## Weather Integration

`GET /api/weather?cityId=` returns the current temperature, feels-like temperature, precipitation probability,
wind, a WMO-based description and the next 12 hours, plus a walking hint that is presented as a hint, not a
safety guarantee.

- **Provider:** [Open-Meteo](https://open-meteo.com/), free for non-commercial use and without an API key, so
  no secret reaches the frontend. Data are under CC BY 4.0, and the widget links the source next to the data.
- **Implementation:** an `IWeatherProvider` typed `HttpClient` with a 5 s timeout, coordinates taken from the
  city profile in PostgreSQL, input validation (400), unknown city or city without coordinates (404).
- **Caching:** Redis, 15 minutes per city, which keeps the number of provider calls far below its limits.
- **Failure handling:** a timeout, network error, HTTP error or invalid payload yields 503 and is not cached;
  the rest of the site keeps working and the widget shows an "unavailable" state with a retry button. No
  weather values are ever invented.

## Microservices

| Service | Responsibility |
| --- | --- |
| ThemeTrail API ([`backend/ThemeTrail.Api`](backend/ThemeTrail.Api)) | Public REST API, caching, publishing refresh commands, invalidating the cache on `CatalogUpdated` |
| Catalog Enrichment Service ([`backend/services/ThemeTrail.EnrichmentService`](backend/services/ThemeTrail.EnrichmentService)) | Consumes refresh commands. It re-fetches one city from Wikidata, Commons and OSRM, validates it, imports it in one transaction and publishes `CatalogUpdated` |
| Data Importer CLI ([`backend/tools/ThemeTrail.DataImporter`](backend/tools/ThemeTrail.DataImporter)) | `fetch` → `paths` → `validate` → `import` pipeline that builds the catalogue reproducibly |

The services share only message contracts ([`backend/shared/ThemeTrail.Contracts`](backend/shared/ThemeTrail.Contracts)).
They are built, configured and deployed independently.

## RabbitMQ

- **Exchanges:** `themetrail.commands` (direct), `themetrail.events` (topic) and `themetrail.dlx` (dead letters).
- **Delivery:**
  - Persistent messages with publisher confirms.
  - Manual acknowledgements with prefetch 1.
  - Retry with an attempt counter (up to 3 attempts).
- **Dead-letter queues:** a poison message goes to its dead-letter queue immediately.
- **Idempotency:** the message id is stored in `processed_message` in the same transaction as the import, so a
  redelivered command does not import twice. It only re-announces `CatalogUpdated`.
- **Tracing:** `traceparent` and `x-correlation-id` are propagated in message headers, so one request can be
  followed across both services.

## Redis

Read-through caching decorators wrap the catalogue services. They are enabled only when Redis is configured.

- **Keys** are versioned per city (`tt:v1:{scope}:g{generation}:{name}`). `CatalogUpdated` increments the
  city's generation counter, which invalidates its cached entries without scanning keys.
- **Limits:** a 10-minute TTL (15 minutes for weather, 24 hours for directions; directions are stored per
  route and travel mode in the city's scope) and a 250 ms command timeout.
- **Failure handling:** if Redis is unavailable, the API serves data from PostgreSQL and readiness reports
  `Degraded` with HTTP 200.
- **Metrics:** hits, misses, errors and invalidations.

## Docker Compose

```bash
cp compose.env.example .env        # set every password and the admin key
docker compose up -d --build --wait
# optional monitoring stack
docker compose -f docker-compose.yml -f deploy/observability/compose.yml up -d --build --wait
```

- **Services:** `db`, `importer` (one-shot catalogue import), `api`, `web` (Caddy), `redis`, `rabbitmq` and
  `enrichment`.
- **Runtime settings:** every service has health checks, CPU and memory limits and restart policies. Data is
  kept on named volumes.
- **Secrets:** they come only from `.env`, which is git-ignored. The template is
  [`compose.env.example`](compose.env.example).
- **Production overlay:** [`deploy/docker-compose.prod.yml`](deploy/docker-compose.prod.yml) uses GHCR images
  with an immutable `IMAGE_TAG` (`sha-<commit>`). It never uses `latest`.
- **Local addresses:**

  | Tool | Address |
  | --- | --- |
  | Website | `http://localhost` (`HTTP_PORT`) |
  | Grafana | `http://127.0.0.1:3000` |
  | Prometheus | `http://127.0.0.1:9090` |
  | Alertmanager | `http://127.0.0.1:9093` |
  | RabbitMQ management | `http://127.0.0.1:15672` |

## Monitoring and Observability

- **Telemetry:** OpenTelemetry SDKs in both services export traces, metrics and logs to the
  [OpenTelemetry Collector](deploy/observability/otel-collector/config.yaml).
- **Storage:** Prometheus stores the metrics, Tempo the distributed traces and Loki the logs.
- **Grafana:** datasources and the "ThemeTrail overview" dashboard are provisioned automatically. The
  dashboard shows request rate, latency percentiles, error ratio, CPU and memory, cache hit ratio, RabbitMQ
  queue depth and service readiness.
- **Alerting:** [alert rules](deploy/observability/prometheus/alerts.yml) cover service readiness, error rate,
  latency, cache errors, dead-lettered messages, queue backlog, scrape targets and host resources. Alertmanager
  routes the alerts. Notification delivery, for example to Telegram, still has to be configured with a token.

## Software Testing

| Suite | Tool | Location | Last result |
| --- | --- | --- | --- |
| API unit tests | xUnit, NSubstitute | [`backend/tests/ThemeTrail.Api.UnitTests`](backend/tests/ThemeTrail.Api.UnitTests) | 350 passed |
| API integration tests (PostgreSQL, Redis and RabbitMQ in containers) | xUnit, Testcontainers | [`backend/tests/ThemeTrail.Api.IntegrationTests`](backend/tests/ThemeTrail.Api.IntegrationTests) | 196 passed |
| Enrichment service tests | xUnit, Testcontainers | [`backend/tests/ThemeTrail.EnrichmentService.Tests`](backend/tests/ThemeTrail.EnrichmentService.Tests) | 55 passed |
| Data importer tests | xUnit, Testcontainers | [`backend/tests/ThemeTrail.DataImporter.Tests`](backend/tests/ThemeTrail.DataImporter.Tests) | 189 passed |
| SQL tests | PL/pgSQL scripts | [`database/`](database), [`database/migrations/`](database/migrations) | run inside the integration fixture |
| Frontend unit and component tests | Vitest, React Testing Library | `src/**/*.test.{js,jsx}` | 296 passed |
| End-to-end, accessibility and responsive tests | Playwright, axe-core | [`e2e/`](e2e) | 27 desktop + 12 mobile/tablet passed; 5 more run against the real API on demand |
| API black-box tests | Postman / Newman | [`tests/api/`](tests/api) | 24 requests, 107 assertions passed |
| Load test | k6 | [`tests/load/`](tests/load) | 50 VUs, 0 errors; p95 3.65 ms with Redis and 89.6 ms without Redis (Dec 7, ten-city catalogue) |

Run locally:

```bash
# Backend: build with warnings as errors, format check, vulnerable packages, all tests, coverage ≥ 80 %
pwsh backend/scripts/Invoke-QualityGate.ps1 -MinimumLineCoverage 80 -MinimumBranchCoverage 80
# Frontend
npm ci && npm run lint && npx vitest run --coverage && npm run build && npx playwright test
# API suite against a running stack
docker run --rm -v "$PWD/tests/api:/etc/newman" postman/newman:6-alpine run ThemeTrail.postman_collection.json \
  -e local.postman_environment.json --env-var baseUrl=http://host.docker.internal
```

Docker must be running for the backend integration tests (Testcontainers).

## Code Coverage

| Component | Lines | Branches | Tool |
| --- | --- | --- | --- |
| Backend (all projects, merged) | 95.8 % | 90.0 % | Coverlet + ReportGenerator |
| Frontend | 96.8 % | 90.5 % | Vitest (v8) |

CI fails if line or branch coverage drops below 80 %. HTML coverage reports are published as the
`backend-coverage` and `frontend-coverage` artifacts of every pipeline run.

## CI/CD

Pipeline: [`.github/workflows/ci.yml`](.github/workflows/ci.yml) ·
runs: [GitHub Actions](https://github.com/Gleeberey/ThemeTrail/actions)

1. **Backend quality gate:**
   - Release build with warnings as errors, `dotnet format` and a vulnerable-package check.
   - All tests, with Testcontainers.
   - Coverage gate.
2. **Frontend quality gate:**
   - ESLint, Prettier and Vitest with a coverage gate.
   - Production build, `npm audit` and Playwright.
3. **CodeQL** static analysis for C# and JavaScript/TypeScript.
4. **Container images:**
   - Builds the API, web, importer and enrichment images.
   - Runs a Compose smoke test of the whole stack: health, catalogue, admin endpoint and the Postman suite.
   - Pushes to GHCR from `main` and `develop`.
5. **Deploy to production:** runs on every push to `main` once the images and CodeQL pass. Over SSH it
   backs up the database (with a restore check), pulls the images with the new immutable tag, restarts the
   stack and then checks `https://themetrail.duckdns.org/health/ready`.

## Local Installation and Running

**Full stack:** Docker Desktop is required. See [Docker Compose](#docker-compose).

**Development mode:** requires Node.js 22+, the .NET SDK 10 and PostgreSQL 17.

```bash
git clone https://github.com/Gleeberey/ThemeTrail.git && cd ThemeTrail
npm install
npm run dev                         # http://localhost:5173
# API (connection string via User Secrets, never committed)
dotnet user-secrets set "ConnectionStrings:ThemeTrailDatabase" "<connection string>" --project backend/ThemeTrail.Api
dotnet run --project backend/ThemeTrail.Api --launch-profile https   # Scalar: https://localhost:7025/scalar/v1
```

To develop the frontend without a backend, set `VITE_USE_MOCK_API=true`.

## Documentation

- [Backend documentation](docs/backend.md): architecture, endpoints, error handling, security, logging.
- [Database documentation](docs/database.md): ER diagram, data dictionary, constraints, roles, setup.
- [Frontend documentation](docs/frontend.md): architecture, routing, state, API client, tests.
- API reference: the OpenAPI document and the Scalar UI at `/scalar/v1` (Development).

## Known Limitations

- **Catalogue data:** some place addresses and Russian descriptions are still being verified against sources.
- **Weather:** the forecast depends on the free Open-Meteo service; when it is unavailable the widget says so.
- **Directions:** cycling and driving routes depend on the free FOSSGIS OSRM servers (light use only, one
  request per second). Durations do not include traffic. The "finish on foot" distance is a straight line.
- **Translations:** catalogue translations are AI-assisted and not yet proofread by native speakers. Place names
  missing in Wikidata are shown in English (or Russian); some Wikidata labels start with a lower-case letter. The
  catalogue refresh through the enrichment service updates Russian content only; translations are updated by
  the importer.
- **Microservices:** two services only (API and enrichment); there is no dedicated API gateway.
- **Static analysis:** CodeQL is used instead of SonarQube.
- **Alerts:** notifications are not connected to a channel yet.

## Production Deployment Status

ThemeTrail is **live at https://themetrail.duckdns.org**.

- **Server:** a VPS with 4 vCPU and 8 GB RAM, Ubuntu 24.04.
  - Login with SSH keys only; password login is off.
  - The firewall (ufw) allows only ports 22, 80 and 443.
  - fail2ban and automatic security updates are on.
- **Stack:** `docker-compose.yml` + `deploy/docker-compose.prod.yml` + `deploy/observability/compose.yml`
  in `/opt/themetrail`, with the CI images from GHCR (`sha-<commit>` tags). Secrets are kept in the
  server's `.env`.
- **HTTPS:** Caddy gets and renews the Let's Encrypt certificate itself; HTTP redirects to HTTPS.
- **Backups:** [`deploy/scripts/backup-db.sh`](deploy/scripts/backup-db.sh) runs every night by cron. Each dump
  is checked by restoring it into a scratch database; dumps are kept for 14 days.
- **Monitoring:** Grafana, Prometheus and Alertmanager listen only on `127.0.0.1` of the server. Open them
  through an SSH tunnel, for example `ssh -L 3000:127.0.0.1:3000 deploy@<server>`, then http://localhost:3000.
- **Rollback:** set `IMAGE_TAG` in the server's `.env` to an earlier `sha-<commit>` tag and run the same
  `docker compose ... pull` and `up -d --wait`. Migrations only add things and are not rolled back.
