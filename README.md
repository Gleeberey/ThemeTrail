# ThemeTrail

ThemeTrail is a web application for discovering thematic walking routes in different cities. The current frontend prototype focuses on Vilnius.

## Current Status

- **Frontend:** React single-page application with routing, theme selection, route catalog, route details, search, sorting, route-preference form, loading and error states, and a mock HTTP API.
- **Database:** local PostgreSQL relational schema, initial dataset, integrity rules, views, administrative procedure, restricted application role and SQL tests.
- **Backend:** ASP.NET Core Web API and PostgreSQL integration are planned, not yet implemented.
- **Deployment:** public deployment is pending.

Route preferences can be configured and saved in the current frontend, but they do not yet generate personalized itineraries. The current frontend reads mock data; it is not yet connected to PostgreSQL.

## Technology Stack

| Area | Technologies |
|---|---|
| Frontend | React, JavaScript, Vite, CSS, React Router, Zustand |
| Mock API | Mock Service Worker (MSW) |
| Frontend testing | Vitest, React Testing Library, Playwright |
| Code quality | ESLint, Prettier |
| Database | PostgreSQL 17, SQL, PL/pgSQL, pgAdmin 4 |
| Planned backend | C#, ASP.NET Core Web API, Entity Framework Core, Npgsql |
| Version control | Git, GitHub |

## Documentation

- [Frontend documentation](docs/frontend.md) — architecture, user flow, routing, state management, API contract, error handling and tests.
- [Database documentation](docs/database.md) — ER diagram, data dictionary, normalization, constraints, indexes, views, procedure, security, testing and reproducible setup.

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

## Frontend Architecture

### SPA and Routing

React Router provides client-side navigation:

| Path | Page |
|---|---|
| `/` | Home |
| `/routes` | Route catalog |
| `/routes/:themeId` | Route details |
| `/about` | About |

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

### Database

After database setup, run `database/queries.sql` for demonstration queries and execute the five SQL test scripts in a development database as an administrator. The scripts use transactions and ROLLBACK to avoid persisting test row changes.

| SQL test suite | Confirmed result (December 4, 2026) |
|---|---:|
| Integrity | 8/8 |
| Constraints | 7/7 |
| Access control | 5/5 |
| Views | 4/4 |
| Stored procedure | 10/10 |
| **Total** | **34/34** |

Additional manual checks confirmed five demonstration queries, both views, independent application-role access and the password-verifier format. These are separate from the automated test count.

Across the two development stages, 13 frontend and 34 database test cases have passed in their respective last confirmed runs. This is not a single combined test run, a coverage percentage, or evidence of complete application integration. Backend, integration and production testing remain pending.

## Project Structure

```text
ThemeTrail/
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

The next development stages are real backend integration, public deployment, catalog expansion, factual data and image-license verification, map integration and end-to-end testing of the full application.

The initial expansion target is ten cities, with further expansion depending on project scope and time. Geographic coordinates and realistic route durations are not yet populated, and some image references remain temporary. These are planned improvements rather than completed functionality.

Database and frontend changes are maintained through Git feature branches, `develop` and `main`. Future database migrations will be versioned and tested separately from initial setup scripts.
