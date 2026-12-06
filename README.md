# ThemeTrail

ThemeTrail is a web application for discovering thematic walking routes in different cities. The current frontend prototype focuses on Vilnius.

## Current Status

- **Frontend:** React single-page application with routing, theme selection, route catalog, route details, search, sorting, route-preference form, loading and error states, and a mock HTTP API.
- **Database:** local PostgreSQL relational schema, initial dataset, integrity rules, views, administrative procedure, restricted application role and SQL tests.
- **Backend:** implemented on the `feature/backend` branch (not yet merged to `develop` or `main`): ASP.NET Core Web API (.NET 10) with EF Core 10 and Npgsql (Database First). It provides eight REST endpoints: `GET /api/cities`, `GET /api/themes`, `GET /api/themes/{slug}`, `GET /api/routes` (with `cityId`, `themeId`, `search` and `sort`), `GET /api/routes/{id}`, `GET /api/places`, `GET /api/places/{id}` and `POST /api/routes/recommendations`. It also includes Problem Details errors, structured JSON logging with a correlation ID, CORS, health checks (`/health/live`, `/health/ready`), OpenAPI and Scalar in Development, and security hardening.
- **Deployment:** public deployment is pending.
- **Pending:** automated backend tests and coverage (Stage 5), frontend integration with the backend, and deployment.

Route preferences can be configured and saved in the current frontend, but they do not yet generate personalized itineraries. The frontend still uses the mock API; its integration with the backend is a later stage.

## Technology Stack

| Area             | Technologies                                                           |
| ---------------- | ---------------------------------------------------------------------- |
| Frontend         | React, JavaScript, Vite, CSS, React Router, Zustand                    |
| Mock API         | Mock Service Worker (MSW)                                              |
| Frontend testing | Vitest, React Testing Library, Playwright                              |
| Code quality     | ESLint, Prettier                                                       |
| Database         | PostgreSQL 17, SQL, PL/pgSQL, pgAdmin 4                                |
| Backend          | C#, ASP.NET Core Web API (.NET 10), EF Core 10, Npgsql, Scalar/OpenAPI |
| Version control  | Git, GitHub                                                            |

## Documentation

- [Frontend documentation](docs/frontend.md) — architecture, user flow, routing, state management, API contract, error handling and tests.
- [Database documentation](docs/database.md) — ER diagram, data dictionary, normalization, constraints, indexes, views, procedure, security, testing and reproducible setup.
- [Backend documentation](docs/backend.md)

## Frontend Setup

Install Node.js and npm before running the frontend. Clone the repository and install dependencies:

```bash
git clone https://github.com/Gleeberey/ThemeTrail.git
cd ThemeTrail
npm install
```

On Windows PowerShell, if npm scripts are restricted, use `npm.cmd install` instead.

Start the development server:

```bash
npm run dev
```

The application is normally available at `http://localhost:5173/`.

### Build, Preview and Lint

```bash
npm run build
npm run preview
npm run lint
```

On Windows PowerShell:

```powershell
npm.cmd run build
npm.cmd run preview
npm.cmd run lint
```

The production preview normally runs at `http://localhost:4173/`. The mock API is enabled by default for development and production preview. Set `VITE_USE_MOCK_API=false` when the real backend is ready and the API configuration is updated.

## Backend Setup

Prerequisites: .NET SDK 10 and PostgreSQL with the database set up as described in [Database Setup](#database-setup).

Configure the connection string with User Secrets (placeholder shown; never commit credentials):

```bash
dotnet user-secrets set "ConnectionStrings:ThemeTrailDatabase" "<connection string for themetrail_app>" --project backend/ThemeTrail.Api/ThemeTrail.Api.csproj
```

In production, the connection string is supplied through the environment variable `ConnectionStrings__ThemeTrailDatabase`.

Restore tools and packages, then run the API:

```bash
dotnet tool restore
dotnet restore backend/ThemeTrail.Api/ThemeTrail.Api.csproj
dotnet run --project backend/ThemeTrail.Api/ThemeTrail.Api.csproj --launch-profile https
```

The API is available at `https://localhost:7025` (HTTP on port 5198 redirects to HTTPS). In Development, Scalar is available at `https://localhost:7025/scalar/v1` and the OpenAPI document at `https://localhost:7025/openapi/v1.json`. If the HTTPS development certificate is not trusted, run `dotnet dev-certs https --trust`.

See the [backend documentation](docs/backend.md) for details.

## Frontend Architecture

### SPA and Routing

React Router provides client-side navigation:

| Path               | Page          |
| ------------------ | ------------- |
| `/`                | Home          |
| `/routes`          | Route catalog |
| `/routes/:themeId` | Route details |
| `/about`           | About         |

Reusable components include `Header`, `Footer`, `ThemeSelector`, `PlaceCard`, `RoutePlannerForm`, `RouteFilters` and `ErrorBoundary`.

### State Management and Forms

Zustand stores global route preferences in `src/store/routePreferencesStore.js`, including theme, city, duration and start point. Page-specific React state manages loading, errors, validation, search and sorting. The route form supports controlled inputs and validation; route personalization based on these inputs remains future work.

### Service Layer and Mock API

`src/services/routeService.js` centralizes HTTP requests. MSW intercepts requests using `src/mocks/handlers.js`, `src/mocks/browser.js` and `public/mockServiceWorker.js`.

```text
GET /api/themes
GET /api/themes/:themeId
```

The current mock `themeId` is a numeric index into prototype data, not a PostgreSQL identifier. The contract will be aligned with the real backend before integration.

The catalog and details pages support loading, empty and request error states. The route page distinguishes HTTP 401, 403, 404, 500 and network errors. An Error Boundary provides a fallback for unexpected rendering failures.

## Database

The local PostgreSQL database is named `themetrail` and currently includes five tables: `cities`, `themes`, `routes`, `places` and `route_places`.

The initial catalog contains one city, three themes, three routes and twelve places, with twelve route-place links. It supports multiple cities and reusable places without duplicating their descriptive records.

The database includes primary and foreign keys, UNIQUE and CHECK constraints, two explicit indexes, two integrity functions, three triggers, two SQL views, one administrative stored procedure and a read-only application login (`themetrail_app`). The stored password verifier format for both local login roles was verified as SCRAM-SHA-256.

### Database Setup

PostgreSQL 17 and a SQL client such as pgAdmin 4 are required for database development. The frontend mock API can be used without installing PostgreSQL.

For a fresh local database, create `themetrail` and run the following scripts as an administrator, in this order:

```text
1. database/schema.sql
2. database/seed.sql
3. database/integrity.sql
4. database/access_control.sql
5. database/views.sql
6. database/procedures.sql
```

The access-control script assumes the application role does not already exist. Configure its password separately; never commit credentials. If the role already exists, review and apply the database-specific grants as described in the [database setup instructions](docs/database.md#17-database-setup-and-reproduction). The initial schema and seed scripts are not migrations and must not be blindly repeated on a populated database.

## Testing

### Frontend

Run Vitest and Playwright:

```bash
npx vitest run
npx playwright test
```

Windows PowerShell:

```powershell
npx.cmd vitest run
npx.cmd playwright test
```

If Playwright browser binaries are not installed, run `npx playwright install` (or `npx.cmd playwright install` on Windows PowerShell).

Vitest covers theme selection, route preferences, filtering and route-page error handling. Playwright covers theme selection and successful route-form submission. The most recent confirmed frontend results (December 3, 2026) were 11/11 Vitest tests and 2/2 Playwright tests, with successful lint, production build and production preview checks.

### Backend

With the API running, the scripted HTTP regression checks can be executed:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File backend/scripts/Invoke-RegressionChecks.ps1
```

The most recent confirmed result (December 7, 2026) was 56/56 checks passed. This is a scripted HTTP regression, not a unit or integration test suite, and it provides no coverage measurement. The dependency audit (NuGet packages including transitive dependencies, and npm with `--omit=dev`) was clean on December 7, 2026.

### Database

After database setup, run `database/queries.sql` for demonstration queries and execute the five SQL test scripts in a development database as an administrator. The scripts use transactions and ROLLBACK to avoid persisting test row changes.

| SQL test suite   | Confirmed result (December 4, 2026) |
| ---------------- | ----------------------------------: |
| Integrity        |                                 8/8 |
| Constraints      |                                 7/7 |
| Access control   |                                 5/5 |
| Views            |                                 4/4 |
| Stored procedure |                               10/10 |
| **Total**        |                           **34/34** |

Additional manual checks confirmed five demonstration queries, both views, independent application-role access and the password-verifier format. These are separate from the automated test count.

Across the two development stages, 13 frontend and 34 database test cases have passed in their respective last confirmed runs. This is not a single combined test run, a coverage percentage, or evidence of complete application integration. Automated backend tests and coverage, integration and production testing remain pending.

## Project Structure

```text
ThemeTrail/
├── backend/
│   ├── ThemeTrail.Api/    ASP.NET Core Web API
│   └── scripts/           Regression check scripts
├── database/          PostgreSQL setup, queries and tests
├── docs/              Technical documentation
├── e2e/               Playwright tests
├── public/            Static assets and mock service worker
├── src/
│   ├── components/    Reusable UI components
│   ├── data/          Prototype catalog
│   ├── mocks/         Mock HTTP API
│   ├── pages/         Application pages
│   ├── services/      API service layer
│   └── store/         Global route preferences
└── README.md
```

## Planned Integration and Development

```mermaid
flowchart TD
    A[React Frontend] --> B[Frontend Service Layer]
    B --> C[ASP.NET Core Web API]
    C --> D[EF Core / Npgsql]
    D --> E[PostgreSQL]
```

The backend is implemented; the frontend still uses the mock API. The next development stages are automated backend tests, frontend integration with the backend, deployment, data expansion and map integration.

The initial expansion target is ten cities, with further expansion depending on project scope and time. Geographic coordinates and realistic route durations are not yet populated, and some image references remain temporary. These are planned improvements rather than completed functionality.

Database, backend and frontend changes are maintained through Git feature branches, `develop` and `main`. Future database migrations will be versioned and tested separately from initial setup scripts.
