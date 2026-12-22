# ThemeTrail — Backend Documentation

**Status:** Core business logic, REST API, Stage 4 security and error handling and Stage 5 automated testing implemented. 74 unit and 89 integration tests pass; merged line coverage 100%, branch coverage 93.9%; the backend quality gate passes.
**Last updated:** December 7, 2026.

## 1. Overview

ThemeTrail is an application for discovering thematic walking routes. Its backend provides a REST API for retrieving cities, themes, routes and places, searching and filtering the route catalog, and generating recommendations based on ordered user preferences.

The backend is implemented using ASP.NET Core Web API and Entity Framework Core with an existing PostgreSQL database. Vilnius is the pilot city. The data model and API support city-based filtering so that the catalog can be expanded without creating separate controllers for each city.

The current API is read-only with respect to the database, including the recommendation operation. The React frontend currently uses its mock API; integration with the real backend is a subsequent development stage.

## 2. Technology Stack

| Technology                | Version / purpose                                       |
| ------------------------- | ------------------------------------------------------- |
| .NET SDK                  | 10.0.404                                                |
| ASP.NET Core Web API      | 10.0                                                    |
| Entity Framework Core     | 10.0.15                                                 |
| EF Core CLI               | 10.0.15                                                 |
| Npgsql EF Core Provider   | 10.0.4                                                  |
| PostgreSQL                | 17                                                      |
| ASP.NET Core OpenAPI      | 10.0.15 (OpenAPI 3.1.1 document)                        |
| Scalar.AspNetCore         | 3.4.3 (interactive API documentation, Development only) |
| ASP.NET Core User Secrets | Local connection-string storage                         |

## 3. Application Architecture

The backend follows a layered architecture within a single ASP.NET Core application.

| Layer       | Responsibility                                                            |
| ----------- | ------------------------------------------------------------------------- |
| Controllers | HTTP request handling, response status codes and model validation         |
| Services    | Application logic, database queries, filtering and recommendation ranking |
| DTOs        | Explicit API request and response contracts                               |
| Data        | Entity Framework Core database context and relational mappings            |
| Models      | Entity classes generated from the existing PostgreSQL schema              |

Controllers depend on service interfaces. Application services and the database context are registered through dependency injection with scoped lifetimes. DTOs separate the public API from database entity models.

```mermaid
flowchart TD
    Client[HTTP Client]
    Cities[CitiesController]
    Themes[ThemesController]
    Routes[RoutesController]
    Places[PlacesController]
    Recommendations[RecommendationsController]
    CityService[ICityService / CityService]
    ThemeService[IThemeService / ThemeService]
    RouteService[IRouteService / RouteService]
    PlaceService[IPlaceService / PlaceService]
    RecommendationService[IRecommendationService / RecommendationService]
    Context[ThemeTrailDbContext]
    Provider[Npgsql]
    Database[(PostgreSQL)]

    Client --> Cities
    Client --> Themes
    Client --> Routes
    Client --> Places
    Client --> Recommendations
    Cities --> CityService
    Themes --> ThemeService
    Routes --> RouteService
    Places --> PlaceService
    Recommendations --> RecommendationService
    RecommendationService --> RouteService
    CityService --> Context
    ThemeService --> Context
    RouteService --> Context
    PlaceService --> Context
    Context --> Provider
    Provider --> Database
```

The diagram represents the implemented API architecture, not a deployed microservice system. RecommendationService reuses IRouteService instead of duplicating database retrieval logic.

### 3.1. Project Structure

```text
ThemeTrail/
├── backend/
│   ├── ThemeTrail.Api/
│   │   ├── Controllers/
│   │   │   ├── CitiesController.cs
│   │   │   ├── ThemesController.cs
│   │   │   ├── RoutesController.cs
│   │   │   ├── PlacesController.cs
│   │   │   └── RecommendationsController.cs
│   │   ├── DTOs/
│   │   │   ├── CityDto.cs
│   │   │   ├── ThemeDto.cs
│   │   │   ├── RouteDto.cs
│   │   │   ├── PlaceDto.cs
│   │   │   ├── ImageAttributionDto.cs
│   │   │   ├── RouteQueryParameters.cs
│   │   │   └── RecommendationRequestDto.cs
│   │   ├── Data/
│   │   │   └── ThemeTrailDbContext.cs
│   │   ├── Exceptions/
│   │   │   └── GlobalExceptionHandler.cs
│   │   ├── HealthChecks/
│   │   │   └── DatabaseHealthCheck.cs
│   │   ├── Middleware/
│   │   │   ├── CorrelationIdMiddleware.cs
│   │   │   └── RequestLoggingMiddleware.cs
│   │   ├── Models/
│   │   │   ├── City.cs
│   │   │   ├── Theme.cs
│   │   │   ├── Route.cs
│   │   │   ├── Place.cs
│   │   │   └── RoutePlace.cs
│   │   ├── Services/
│   │   │   ├── CityService.cs
│   │   │   ├── ThemeService.cs
│   │   │   ├── RouteService.cs
│   │   │   ├── PlaceService.cs
│   │   │   └── RecommendationService.cs
│   │   ├── Program.cs
│   │   ├── ThemeTrail.Api.csproj
│   │   └── ThemeTrail.Api.http
│   └── scripts/
│       └── Invoke-RegressionChecks.ps1
├── database/
├── docs/
│   ├── backend.md
│   └── database.md
└── dotnet-tools.json
```

The tree lists the main backend files, not every file in the repository. RoutePlaceDto is declared in RouteDto.cs, and RecommendedRouteDto is declared in RecommendationRequestDto.cs.

## 4. Database Integration

### 4.1. Database First Approach

Entity Framework Core reverse engineering was used to generate entity classes and ThemeTrailDbContext from the existing PostgreSQL schema. The following tables are mapped:

| Table        | Responsibility                                  |
| ------------ | ----------------------------------------------- |
| cities       | Supported cities                                |
| themes       | Thematic categories                             |
| routes       | Walking routes associated with a city and theme |
| places       | Points of interest associated with a city       |
| route_places | Route-place associations and visiting order     |

The existing SQL scripts remain the source of truth for schema management. No EF Core migrations have been applied. The API does not create, drop or reseed the database on startup. See [Database Documentation](database.md) for database-specific details.

### 4.2. Relationships and Queries

A city can contain multiple routes and places. A theme can be associated with multiple routes. Routes and places have a many-to-many relationship represented by route_places, which also stores visit_order.

Read-only queries use AsNoTracking, asynchronous execution, cancellation tokens and DTO projection. Filtering and ordering are applied to entity queries before DTO projection. This avoids the LINQ translation issue encountered during the initial Themes API implementation.

Route responses include associated places ordered by visit_order. The application does not require the client to reconstruct route-place relationships manually.

### 4.3. Current Dataset

Stage 6 expanded the catalog from the original Vilnius seed to ten cities. The numbers below were measured in the
integration test database (schema, seed, migrations 001 and 002, then the importer run on `data/enriched/catalog.json`);
see [data-pipeline.md](data-pipeline.md).

| Entity                   | Records |
| ------------------------ | ------: |
| Cities                   |      10 |
| Themes                   |       3 |
| Routes                   |      30 |
| Places                   |     145 |
| Route-place associations |     145 |

Every city has one route per theme (`history`, `architecture`, `heritage`) with 3 to 6 places in walking order. Route ids
1 to 3 are the original Vilnius routes (adopted by the importer, slugs unchanged); the other cities follow in import order
(Warsaw, Kraków, Prague, Berlin, Vienna, Budapest, Riga, Rome, Paris, three routes each). The 145th place is the legacy
Vilnius Wedding Palace, which has no Wikidata item and is left untouched. These identifiers and counts describe the
current dataset, not permanent limits or assumptions of the API.

## 5. Security and Configuration

The backend connects to PostgreSQL using the restricted application role `themetrail_app`, which has read-only access to the application catalog (SELECT only, see `database/access_control.sql`). Administrative database operations are kept separate from normal API operations.

The connection string is stored outside Git using ASP.NET Core User Secrets for local development. The configuration key is `ConnectionStrings:ThemeTrailDatabase`. User Secrets are intended for development and are not an encrypted production secret store. Production credentials will be configured through environment variables or a suitable deployment secret store (for example, `ConnectionStrings__ThemeTrailDatabase`). The `.gitignore` file also excludes `appsettings.*.local.json`, `secrets.json`, `*.pfx`, `*.pem` and `*.key`.

The application validates route parameters, query parameters and recommendation request bodies using ASP.NET Core model validation and Data Annotations. Recommendation requests also implement IValidatableObject for collection-level validation.

The current API does not implement user accounts, authentication or persisted user preferences; the catalog is public and read-only by design. Stage 4 added centralized error handling, structured logging, correlation IDs, CORS, health checks and HTTP hardening, described in sections 9 and 10. Production TLS termination, reverse proxy and forwarded-header configuration remain pending deployment.

## 6. REST API Reference

**Local base URL:** `https://localhost:7025` (the `http://localhost:5198` endpoint responds with a 307 redirect to HTTPS)

The following eight business endpoints have been manually verified. Request and response bodies use JSON where applicable.

| Method | Endpoint                      | Description                              |
| ------ | ----------------------------- | ---------------------------------------- |
| GET    | `/api/cities`                 | Retrieve all cities                      |
| GET    | `/api/themes`                 | Retrieve all themes                      |
| GET    | `/api/themes/{slug}`          | Retrieve a theme by slug                 |
| GET    | `/api/routes`                 | Retrieve, search, filter and sort routes |
| GET    | `/api/routes/{id}`            | Retrieve a route and its ordered places  |
| GET    | `/api/places`                 | Retrieve places; optional `cityId` filter |
| GET    | `/api/places/{id}`            | Retrieve a place by ID                   |
| POST   | `/api/routes/recommendations` | Generate ranked route recommendations    |
| POST   | `/api/routes/plan`            | Plan a walk from a start point within a time budget (section 7.3) |

The OpenAPI specification and the interactive Scalar UI are available only in the Development environment; see section 11. Two operational endpoints, `/health/live` and `/health/ready`, are described in section 9.4.

### 6.1. Cities

```http
GET /api/cities
Accept: application/json
```

Verified response:

```json
[
  {
    "id": 1,
    "name": "Vilnius",
    "countryCode": "LT"
  }
]
```

### 6.2. Themes

```http
GET /api/themes/history
Accept: application/json
```

Verified response:

```json
{
  "id": 1,
  "slug": "history",
  "name": "Исторический Вильнюс",
  "description": "История и архитектура Старого города",
  "icon": "history"
}
```

The current theme slugs are `history`, `architecture` and `heritage`. Theme slugs are stable textual identifiers, whereas route and place detail endpoints use positive integer IDs.

### 6.3. Routes

```http
GET /api/routes/1
Accept: application/json
```

Route responses contain the following fields:

| Field                        | Description                             |
| ---------------------------- | --------------------------------------- |
| id, slug                     | Route identifiers                       |
| cityId, cityName             | Associated city                         |
| themeId, themeSlug           | Associated theme                        |
| title, subtitle, description | Route content                           |
| icon, imageUrl               | Presentation metadata                   |
| durationMinutes              | Optional route duration (estimate)      |
| distanceMeters               | Optional walking distance (estimate)    |
| imageAttribution             | Author, license and source of `imageUrl`, or `null` |
| places                       | Ordered collection of associated places |

Each nested place contains `id`, `name`, `description`, `address`, `imageUrl`, `imageAlt`, `latitude`, `longitude`,
`visitOrder`, `sourceUrl`, `wikidataId` and `imageAttribution`.

`imageAttribution` is `{ "author", "license", "licenseUrl", "sourceUrl" }` for Wikimedia Commons images and `null` for
images without a recorded license. Clients must display it next to the image (CC BY and CC BY-SA require attribution);
see the attribution requirement in [data-pipeline.md](data-pipeline.md). `GET /api/routes?cityId=N` returns only routes
of city N and only places of that city.

### 6.4. Places

```http
GET /api/places/1
Accept: application/json
```

`GET /api/places` accepts an optional positive `cityId` (invalid values return 400; an unknown city returns an empty
list). Place fields: `id`, `cityId`, `cityName`, `name`, `description`, `address`, `latitude`, `longitude`, `imageUrl`,
`imageAlt`, `sourceUrl`, `wikidataId` and `imageAttribution`. Structure of a Stage 6 response (shape and the Wikidata
and Commons facts are checked by the integration tests; the exact values come from `data/enriched/catalog.json`):

```json
{
  "id": 1,
  "cityId": 1,
  "cityName": "Vilnius",
  "name": "Кафедральный собор Вильнюса",
  "address": "Katedros aikštė 1, Vilnius",
  "latitude": 54.685…,
  "longitude": 25.287…,
  "imageUrl": "https://upload.wikimedia.org/…/960px-….jpg",
  "sourceUrl": "https://ru.wikipedia.org/wiki/…",
  "wikidataId": "Q1281237",
  "imageAttribution": {
    "author": "…",
    "license": "CC BY-SA 3.0",
    "licenseUrl": "https://creativecommons.org/licenses/by-sa/3.0",
    "sourceUrl": "https://commons.wikimedia.org/wiki/File:…"
  }
}
```

Image URLs are Wikimedia Commons thumbnails with license data; verification status and exceptions are documented in
[data-pipeline.md](data-pipeline.md).

## 7. Business Logic

### 7.1. Searching, Filtering and Sorting

`GET /api/routes` supports the following optional query parameters:

| Parameter | Validation / accepted values              | Purpose                           |
| --------- | ----------------------------------------- | --------------------------------- |
| cityId    | Positive integer                          | Filter by city                    |
| themeId   | Positive integer                          | Filter by theme                   |
| search    | Maximum 200 characters                    | Case-insensitive substring search |
| sort      | `id`, `title`, `title-desc`; default `id` | Sort routes                       |

Search covers route titles, descriptions, subtitles and associated place names. It does not currently search theme slugs or place descriptions. Leading and trailing whitespace is trimmed; blank search input does not apply a search filter.

PostgreSQL ILIKE is used through the Npgsql provider for case-insensitive search. The escape character `!` and wildcard characters `%` and `_` are escaped so that user-entered search text is interpreted literally. Filters can be combined, and sorting uses the route ID as a secondary key when sorting by title. Text ordering follows the PostgreSQL database collation.

Example requests:

```http
GET /api/routes?cityId=1&themeId=3
GET /api/routes?search=%D1%81%D0%BE%D0%B1%D0%BE%D1%80
GET /api/routes?sort=title-desc
```

The encoded search value is `собор` (cathedral). If no routes match, the endpoint returns HTTP 200 with an empty JSON array.

### 7.2. Recommendation Algorithm

`POST /api/routes/recommendations` accepts ordered user preferences and returns matching routes ranked by priority.

```http
POST /api/routes/recommendations
Content-Type: application/json
Accept: application/json
```

```json
{
  "cityId": 1,
  "preferredThemeIds": [2, 1],
  "limit": 5
}
```

| Request field     | Validation                       |
| ----------------- | -------------------------------- |
| cityId            | Positive integer                 |
| preferredThemeIds | 1–10 unique positive integer IDs |
| limit             | 1–20; default 5                  |

The algorithm performs the following steps:

1. Retrieve routes for the requested city using IRouteService.
2. Exclude routes whose theme is not in the preference list.
3. Assign a one-based preference rank according to the theme's position in the input list.
4. Sort by preference rank, using route ID as a deterministic secondary ordering key.
5. Apply the requested result limit.
6. Return RecommendedRouteDto objects containing `preferenceRank` and the complete `route` DTO.

For the example above, the verified ranking is:

| Preference rank | Route ID | Route title          |
| --------------: | -------: | -------------------- |
|               1 |        2 | Архитектура XX века  |
|               2 |        1 | Исторический Вильнюс |

If a preference does not match any available route, the remaining routes retain their original preference ranks. A nonexistent positive city ID or a preference list with no matching routes returns HTTP 200 with an empty array.

Ranking is implemented in the separate RankRoutes method, allowing the algorithm to be unit tested without a database connection. City filtering occurs in PostgreSQL; ranking and limiting occur in application memory. The current solution is suitable for the small pilot dataset but may require optimization as the catalog grows.

The recommendation endpoint uses POST to accept a structured JSON request; it does not persist preferences or modify database records. Recommendations are deterministic, not machine-learning based.

### 7.3. Walk Planner

`POST /api/routes/plan` accepts `{ cityId, themeId, start: { latitude, longitude }, durationMinutes }` with a budget of 60 to 180 minutes. The candidates are the places of the city's routes of that theme that have coordinates.

1. A start farther than 10 km from every candidate returns 422 with `reason: "start-too-far"` and `distanceMeters`; a theme without places returns 404 with `reason: "no-places"`.
2. `RoutePlanner` (pure, unit tested) chooses and orders the places on walking times estimated from coordinates (straight line ×1.3 at 80 m/min, the importer's factors): the nearest unvisited place while walking plus 10 minutes per place fits the budget, then 2-opt; repeated until nothing changes, at most 6 places, ties broken by place id, so the same request gives the same walk.
3. One FOSSGIS OSRM foot `route` request through the start and the places gives the real walking times, legs and line. If the real walking time differs from the estimate by more than 10 %, the estimate is scaled and the plan is made again; while the real total exceeds the budget by more than 10 minutes, the last place is dropped. If no single place fits, 422 with `reason: "budget-too-short"` and `neededMinutes` is returned.
4. If OSRM is unavailable, the estimated plan is returned with `approximate: true` and no line.

The OSRM `table` service was tested first, but it answered in 7–9 s on the public servers, longer than the 8 s timeout; `route` answers in about 0.1 s. Requests go through the shared 1 request per second gate. The response contains `walkingMinutes`, `stopMinutes`, `totalMinutes`, `budgetMinutes`, `notice` (`time-left` when 30 or more minutes are left, `places-left` when fewer places than possible fit) and the stops with their legs. The start coordinates are not stored, not logged (the planning HTTP client has no request logging and the planner logs no coordinates), removed from trace URLs, and never part of a cache key; the planning settings are in the `Planning` configuration section.

## 8. Input Validation and HTTP Responses

| HTTP status                | Current behavior                                                                      |
| -------------------------- | ------------------------------------------------------------------------------------- |
| 200 OK                     | Successful retrieval or recommendation; collection queries may return an empty array  |
| 400 Bad Request            | Invalid validated parameters, malformed JSON or invalid recommendation input          |
| 404 Not Found              | Requested individual resource is absent, or no endpoint matches the URL               |
| 405 Method Not Allowed     | Unsupported HTTP method on an existing route; the response includes an `Allow` header |
| 413 Content Too Large      | Request body exceeds 16 KB                                                            |
| 415 Unsupported Media Type | Request body with a content type other than JSON                                      |
| 500 Internal Server Error  | Unhandled exception; safe generic message only                                        |
| 503 Service Unavailable    | Returned by `/health/ready` when the database is unreachable                          |

Theme slug length is limited to 100 characters. Numeric route and place IDs must be positive; nonnumeric detail paths do not match the integer route constraint.

All error responses use the `application/problem+json` format described in section 9.1. For example, a missing route returns:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Not Found",
  "status": 404,
  "detail": "Route not found",
  "traceId": "00-...",
  "message": "Route not found",
  "correlationId": "..."
}
```

The `type`, `traceId` and `correlationId` values above are abbreviated or illustrative; the field set is the documented contract. Validation failures additionally contain an `errors` object keyed by field name.

## 9. Error Handling and Observability

### 9.1. Error Contract

Error handling is built from three components registered in Program.cs:

- `GlobalExceptionHandler` (IExceptionHandler) handles unhandled exceptions. It logs the exception type (not the message or stack trace) and returns a Problem Details response. A `BadHttpRequestException` keeps its own status code; every other exception becomes HTTP 500 with the safe message `An unexpected error occurred.` No stack trace or exception message is returned to the client.
- `AddProblemDetails` with a customizer adds the `message` and `correlationId` extension fields to every Problem Details response.
- `UseStatusCodePages` converts empty error responses (for example, 404 for an unknown URL or 405) into Problem Details.

Every error response is `application/problem+json` and contains `status`, `title`, `detail`, `traceId`, `message` and `correlationId`. Validation errors (HTTP 400) also contain an `errors` object. Unsupported methods return 405 with an `Allow` header, a wrong content type returns 415, and a request body larger than 16 KB returns a 413 Problem Details response.

### 9.2. Correlation ID

`CorrelationIdMiddleware` reads the `X-Correlation-ID` request header. A client value is accepted only if exactly one header is present and the value is 1-64 characters from `[A-Za-z0-9_-]`; otherwise a new 32-character hexadecimal GUID is generated. The identifier is returned in the `X-Correlation-ID` response header on every response, included in error bodies and written to every request log entry. Rejecting other characters prevents header and log injection.

The correlation ID is a diagnostic aid, not an authentication mechanism, and it does not yet provide cross-service tracing.

### 9.3. Structured Logging

The console logger uses the JSON formatter with UTC timestamps (`yyyy-MM-ddTHH:mm:ss.fffZ`) and single-line output. `RequestLoggingMiddleware` writes one entry per request containing Method, Route (the route template, not the raw URL), StatusCode, ElapsedMs, TraceId and CorrelationId. The log level is Information for statuses below 400, Warning for 4xx and Error for 5xx. If an exception propagates through the middleware, an Error entry with the exception type is written before the exception handler runs.

The application's own middleware does not log request bodies, query strings or headers. Framework and Entity Framework Core logs (configured at Warning level in `appsettings.json`) may still contain infrastructure details, so access to logs should be restricted.

### 9.4. Health Checks

| Endpoint        | Behavior                                                                                                                  |
| --------------- | ------------------------------------------------------------------------------------------------------------------------- |
| `/health/live`  | Runs no checks; returns 200 while the process responds                                                                    |
| `/health/ready` | Runs the `postgresql` check (tag `ready`, 5-second timeout) using `CanConnectAsync`; returns 200 Healthy or 503 Unhealthy |

The response body contains only `{"status":"Healthy"}` or `{"status":"Unhealthy"}`; no connection details are exposed. In an earlier verification with an isolated Production-environment instance and an unreachable database, `/health/live` returned 200 and `/health/ready` returned 503.

## 10. Security Hardening and Audit

### 10.1. CORS

The `FrontendPolicy` CORS policy takes its origins from the `Cors:AllowedOrigins` configuration section. The Development configuration allows `http://localhost:5173`. The policy permits only GET and POST, the request headers `Content-Type` and `X-Correlation-ID`, exposes `X-Correlation-ID` to browsers, does not allow credentials and uses no wildcard. Production must configure the real frontend origins; with none configured, no origin is allowed. A request from an untrusted origin receives no `Access-Control-Allow-Origin` header.

### 10.2. HTTP Hardening

Hardening was committed as b39fb44:

- The Kestrel `Server` header is removed.
- The maximum request body size is 16 KB (the only JSON body, the recommendation request, is much smaller).
- `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer` and `X-Frame-Options: DENY` are added to every response, including error responses.
- HSTS is enabled outside the Development environment. It cannot be observed on the local HTTP-only test instance and must be verified after deployment.
- HTTP requests are redirected to HTTPS (307).

### 10.3. Security Audit (Stage 4.9)

This was a bounded local review of the repository and a locally running instance. It was not a penetration test.

| Area                                  | Result                                                                                                                                                                                       |
| ------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| NuGet packages (including transitive) | No vulnerable packages: OpenApi 10.0.15, EF Core Design 10.0.15, Npgsql.EntityFrameworkCore.PostgreSQL 10.0.4, Scalar.AspNetCore 3.4.3                                                       |
| npm dependencies                      | `npm audit --omit=dev`: 0 vulnerabilities                                                                                                                                                    |
| Secrets                               | No secrets found in tracked files or Git history (text search for `Password=` and `Pwd=`)                                                                                                    |
| SQL injection                         | No raw SQL; queries use LINQ and `EF.Functions.ILike` with escaped `!`, `%`, `_` and a parameterized pattern. Live requests with `' OR 1=1 --`, `%` and `_` returned 200 with an empty array |
| Input validation                      | 1000 theme IDs, overflowing integers and a 201-character search string returned 400; malformed JSON returned 400; `text/plain` returned 415; PUT, DELETE and PATCH returned 405              |
| Correlation ID                        | Header injection attempts were rejected and replaced by a generated ID                                                                                                                       |
| CORS                                  | An untrusted origin received no `Access-Control-Allow-Origin` header                                                                                                                         |
| Database privileges                   | The application role `themetrail_app` is SELECT-only according to `database/access_control.sql`                                                                                              |

### 10.4. Deferred Items

| Item                                             | Reason / plan                                                                                                   |
| ------------------------------------------------ | --------------------------------------------------------------------------------------------------------------- |
| `AllowedHosts` is `*`                            | Set the real host at deployment or in the reverse proxy                                                         |
| Rate limiting                                    | Data is public and read-only; add at deployment or later through AddRateLimiter                                 |
| Pagination                                       | The dataset is small; add when the catalog grows                                                                |
| Framework parser messages in 400 bodies          | System.Text.Json messages can reveal framework type names; low severity, cosmetic                               |
| Authentication                                   | The catalog is public and read-only by design; a future admin or import function will need a separate mechanism |
| 500 path                                         | Verified earlier only through an isolated instance                                                              |
| Production TLS, reverse proxy, forwarded headers | Pending deployment                                                                                              |

## 11. API Documentation

In the Development environment the application exposes an OpenAPI 3.1.1 document at `/openapi/v1.json` and the Scalar UI (Scalar.AspNetCore 3.4.3) at `/scalar/v1`. Neither is mapped in other environments.

Known documentation gaps: the generated ProblemDetails schema does not list the extra fields `message`, `traceId` and `correlationId`, and the global 500 response and the health endpoints are not described in the generated specification.

## 12. Local Development and Reproduction

Prerequisites: .NET SDK 10.0, PostgreSQL 17, an initialized ThemeTrail database and the restricted application role. Use the existing database documentation and SQL scripts to prepare a new database; do not rerun initialization scripts against an already populated database without checking their behavior.

Run the following commands from the repository root in PowerShell:

```powershell
dotnet restore backend/ThemeTrail.Api/ThemeTrail.Api.csproj
dotnet tool restore
```

For a new local setup, configure User Secrets without placing the password in Git or typing it directly into a command argument:

```powershell
$securePassword = Read-Host "PostgreSQL application password" -AsSecureString
$credential = New-Object System.Net.NetworkCredential('', $securePassword)
if ([string]::IsNullOrWhiteSpace($credential.Password)) {
    throw 'The database password must not be empty.'
}
$connectionString = [System.Data.Common.DbConnectionStringBuilder]::new()
$connectionString['Host'] = 'localhost'
$connectionString['Port'] = 5432
$connectionString['Database'] = 'themetrail'
$connectionString['Username'] = 'themetrail_app'
$connectionString['Password'] = $credential.Password
@{ ConnectionStrings = @{ ThemeTrailDatabase = $connectionString.ConnectionString } } |
    ConvertTo-Json -Depth 3 |
    dotnet user-secrets set --project backend/ThemeTrail.Api/ThemeTrail.Api.csproj
Remove-Variable securePassword, credential, connectionString
```

Adjust host and port if the local PostgreSQL configuration differs. The project's UserSecretsId is already configured. This setup example is provided for reproducibility; it does not need to be rerun on an already configured workstation.

Build and start the backend:

```powershell
dotnet build backend/ThemeTrail.Api/ThemeTrail.Api.csproj
dotnet dev-certs https --trust
dotnet run --project backend/ThemeTrail.Api/ThemeTrail.Api.csproj --launch-profile https
```

The `dotnet dev-certs https --trust` command is needed once per workstation to trust the ASP.NET Core development certificate. The main URL is `https://localhost:7025`; `http://localhost:5198` returns a 307 redirect to HTTPS.

In a second terminal, send a smoke-test request:

```powershell
curl.exe -i https://localhost:7025/api/cities
```

Additional request examples are stored in [ThemeTrail.Api.http](../backend/ThemeTrail.Api/ThemeTrail.Api.http). Stop the running backend with Ctrl+C before rebuilding to avoid Windows executable-file locking errors. The development certificate is for local use only; deployment HTTPS configuration remains pending.

## 13. Verification Results

**Verification dates:** December 6, 2026 (manual functional testing); December 7, 2026 (Stage 4 regression checks).

### 13.1. Infrastructure and Database Verification

| Verification                      | Result                                                                |
| --------------------------------- | --------------------------------------------------------------------- |
| Backend compilation               | Passed                                                                |
| ASP.NET Core startup              | Passed                                                                |
| Initial OpenAPI generation        | Passed                                                                |
| PostgreSQL reverse engineering    | Passed                                                                |
| Database model compilation        | Passed                                                                |
| Database connectivity             | Passed                                                                |
| SQL query execution               | Passed                                                                |
| UTF-8 data retrieval              | Passed for verified catalog responses                                 |
| Initial NuGet vulnerability audit | No known vulnerable packages detected by the configured audit sources |

The following SQL query was observed in the application logs during the initial Cities API verification:

```sql
SELECT c.id, c.name, c.country_code
FROM cities AS c
ORDER BY c.name;
```

Observed database command execution time: 12 ms. This is a single observation, not a performance benchmark.

### 13.2. Manual Functional Testing

| Component                     | Passed | Planned checks |
| ----------------------------- | -----: | -------------: |
| Cities API                    |      1 |              1 |
| Themes API                    |      6 |              6 |
| Routes API                    |     10 |             10 |
| Places API                    |      8 |              8 |
| Search, filtering and sorting |     20 |             20 |
| Recommendation API            |     15 |             15 |
| **Total**                     | **60** |         **60** |

All eight business endpoints were verified with HTTP requests. The totals describe the agreed manual check plan after corrective changes; repeated requests and earlier failed attempts are not counted as separate planned checks.

### 13.3. Selected Verified Scenarios

| Scenario                                    | Observed result                    |
| ------------------------------------------- | ---------------------------------- |
| Retrieve all routes                         | 3 routes, each containing 4 places |
| Retrieve all places                         | 12 places                          |
| Route visiting order                        | 1, 2, 3, 4 for each route          |
| Filter by city 1                            | 3 matching routes                  |
| Filter by theme 2                           | Architecture route                 |
| Combine city 1 and theme 3                  | Heritage route                     |
| Search `собор` and `СОБОР`                  | History route in both cases        |
| Search `синагога`                           | Heritage route                     |
| Search literal `%` or `_`                   | Empty array, HTTP 200              |
| Sort by title                               | Route IDs 2, 3, 1                  |
| Sort by descending title                    | Route IDs 1, 3, 2                  |
| Invalid search, sort or numeric parameters  | HTTP 400                           |
| Nonexistent route, theme or place           | HTTP 404                           |
| Preferences `[2, 1]`                        | Route IDs 2, 1                     |
| Preferences `[1, 2]`                        | Route IDs 1, 2                     |
| Preferences `[3, 2, 1]`, limit 1            | Route ID 3                         |
| Preferences `[99999, 2]`                    | Route ID 2, preference rank 2      |
| Unknown city or unmatched theme preferences | Empty result, HTTP 200             |
| Empty, duplicate or invalid preferences     | HTTP 400                           |

The recommendation validation checks confirmed HTTP status codes. The individual validation error bodies were not captured in the provided recommendation test output.

### 13.4. Issues Identified and Resolved

| Issue                                                       | Resolution                                                                                                                                     |
| ----------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------- |
| C# Route type name conflict during initial scaffolding      | Explicit entity type alias                                                                                                                     |
| LINQ translation error in the initial Themes API (HTTP 500) | Filter and order database entities before constructing DTOs; subsequent six checks passed                                                      |
| Windows build error MSB3027/MSB3021                         | Stop the running API process before rebuilding; subsequent build passed                                                                        |
| Garbled Cyrillic in an earlier PowerShell file display      | Live API responses confirmed correct Russian text and Lithuanian characters for the verified records; no database encoding changes were needed |

### 13.5. Stage 4 Regression Checks

The script `backend/scripts/Invoke-RegressionChecks.ps1` (Windows PowerShell 5.1, System.Net.Http.HttpClient) sends read-only requests to a running API and does not modify the database. Run it with the API started:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File backend/scripts/Invoke-RegressionChecks.ps1
```

On December 7, 2026, after the security fixes, the result was **Passed 55/55**, exit code 0. After the quality pass (NUL characters in `search` now return 400 instead of 500), a check was added and the result was **Passed 56/56**, exit code 0.

| Area                           | Notes                       |
| ------------------------------ | --------------------------- |
| Cities, themes, routes, places | Business endpoint responses |
| Filters, search, sort          | Query parameter behavior    |
| Validation                     | 9 checks                    |
| Not found                      | 5 checks                    |
| Recommendations                | 11 checks                   |
| Error format                   | Problem Details contract    |
| Correlation ID                 | 4 checks                    |
| Health                         | 2 checks                    |
| HTTPS redirect                 | HTTP to HTTPS 307           |
| CORS                           | 3 checks                    |

Security headers, the absent `Server` header and the 413 `application/problem+json` response for a 20 KB body were verified separately by hand and are not part of the script.

This is scripted smoke and regression testing against a running API; the automated suites are described in section 13.6.

The manual and scripted results do not establish code coverage, load capacity or production readiness.

### 13.6. Automated Tests and Coverage (Stage 5)

| Suite       | Project                                         | Scope                                                                                                                                                                                          | Result (December 7, 2026) |
| ----------- | ----------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------- |
| Unit        | `backend/tests/ThemeTrail.Api.UnitTests`        | Services (EF Core InMemory), controllers, DTO validation, middleware, exception handler, health check (NSubstitute)                                                                            | 74/74 passed              |
| Integration | `backend/tests/ThemeTrail.Api.IntegrationTests` | Full HTTP pipeline through `WebApplicationFactory` against a disposable PostgreSQL 17 container (Testcontainers) built from the repository SQL scripts and the read-only `themetrail_app` role | 89/89 passed, 0 skipped   |

The integration suite runs one container per test run; the author's local `themetrail` database is never used.
The 413 limit (Kestrel `MaxRequestBodySize`, 16 KB) is not applied by the in-memory TestServer, so those two tests start
the API on a real Kestrel server on a random port (`WebApplicationFactory.UseKestrel`, .NET 10).

Merged coverage of the `ThemeTrail.Api` assembly (unit + integration, coverlet + ReportGenerator), scaffolded EF Core
`Models` and `Data` excluded:

| Metric          | Value                                         |
| --------------- | --------------------------------------------- |
| Line coverage   | 100% (547 of 547 coverable lines, 16 classes) |
| Branch coverage | 93.9% (77 of 82)                              |
| Method coverage | 100% (39 of 39)                               |

Measurement correction: the first coverage configuration excluded `CompilerGeneratedAttribute`, which silently removed
every `async` method body and iterator (compiled into generated state-machine classes) from the measurement, so
`GlobalExceptionHandler`, `DatabaseHealthCheck` and `RequestLoggingMiddleware` were missing from the report. The
exclusion was removed; the numbers above include all of them.

Defects found by the first integration run and fixed:

- `ErrorBody_HasMessageTraceIdAndCorrelationId` read the response stream twice (test defect); `AssertProblem` now returns the parsed body.
- The 413 test was skipped because TestServer does not enforce Kestrel limits; it now runs against real Kestrel, with a matching under-limit test.

**Quality gate** — `backend/scripts/Invoke-QualityGate.ps1` fails when any check fails:

1. Release build with warnings as errors (0 warnings).
2. `dotnet format --verify-no-changes`.
3. No known vulnerable NuGet packages, including transitive ones.
4. All unit and integration tests pass.
5. Merged line coverage ≥ 80% and branch coverage ≥ 80% (the EHU minimum is 70%).

High coverage shows that every line runs under a test; it does not prove the absence of defects, load capacity or production readiness.

### 13.7. Data Expansion (Stage 6)

The catalog was expanded to ten cities by `backend/tools/ThemeTrail.DataImporter` (commands `fetch`, `validate`,
`import`; see [data-pipeline.md](data-pipeline.md)). API changes: places gained `wikidataId` and `imageAttribution`
(`author`, `license`, `licenseUrl`, `sourceUrl`); nested route places gained `sourceUrl`, `wikidataId` and
`imageAttribution`; routes gained `distanceMeters` and `imageAttribution`; `GET /api/places` accepts `cityId`.
The EF model was re-scaffolded from a disposable PostgreSQL 17 container after migration 001 (the author's database
was not used); the only manual change to the scaffold output is the `Route` alias in `ThemeTrailDbContext`.

| Suite (December 7, 2026)                         | Result                       |
| ------------------------------------------------ | ---------------------------- |
| `ThemeTrail.Api.UnitTests`                       | 75/75 passed                 |
| `ThemeTrail.DataImporter.Tests` (unit + DB)      | 128/128 passed               |
| `ThemeTrail.Api.IntegrationTests` (multi-city)   | 113/113 passed               |

The API integration fixture applies the base scripts and both migrations, then runs the real importer on
`data/enriched/catalog.json` in a Testcontainers database, so every API test runs on ten cities. Added tests cover
cross-city filtering (each of the ten cities returns exactly its three routes; no place leaks into another city;
city + theme + search combinations), the new response fields and `cityId` filtering of places. Quality gate result with
the importer included in the coverage scope: merged line coverage 94.2% (1385 of 1470 lines), branch coverage 84.2%
(652 of 774), 2 assemblies, gate PASSED.

## 14. Current Limitations

- The catalog contains ten cities (Stage 6); cross-city isolation of the filters is covered by integration tests on the imported data. The real author database has not been migrated yet: it still holds the original Vilnius seed until the procedure in [data-pipeline.md](data-pipeline.md) section 9 is applied with a backup.
- Route distance and duration are straight-line estimates; 85 of 144 addresses are hand-written and need a spot check; descriptions need a human fact check.
- The legacy Vilnius Wedding Palace has no Wikidata item and keeps its unattributed Unsplash image and missing coordinates.
- User preferences are not persisted; the recommendation algorithm is deterministic and ranks city routes in memory.
- Catalog pagination and rate limiting have not been implemented (see section 10.4).
- There is no authentication; the catalog is public and read-only.
- The generated OpenAPI document does not describe the extended ProblemDetails fields, the 500 response or the health endpoints.
- The React frontend still uses the mock API. Its existing index-based navigation and response mapping need adaptation to the real theme and route contracts.
- Production deployment, production HTTPS and reverse proxy configuration, `AllowedHosts`, HSTS verification, production CORS origins, production secret management, CI/CD and monitoring remain pending.

## 15. Development Roadmap

| Stage                            | Status                                                                                                                                                  |
| -------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Backend Foundation               | Completed                                                                                                                                               |
| Database Integration             | Completed                                                                                                                                               |
| Business Logic & REST API        | Completed                                                                                                                                               |
| Security & Error Handling        | Completed: error contract, structured logging, correlation ID, CORS, health checks, HTTP hardening, security audit, regression script and documentation |
| Backend Testing                  | Completed: unit + integration tests (Testcontainers), quality gate script (Stage 5 baseline: 74 unit + 89 integration, 100% line / 93.9% branch on the API; see 13.7 for Stage 6) |
| Data Expansion & Enrichment      | Implemented on the feature branch (Stage 6): 10 cities, 30 routes, 144 places, importer, migrations; not yet applied to the author's local database     |
| Frontend Integration             | Planned: replace mock requests with real API calls and adapt navigation and DTO mapping                                                                 |
| Interactive Map                  | Planned                                                                                                                                                 |
| Production Deployment            | Planned                                                                                                                                                 |
| Advanced Backend & Microservices | Planned: independently deployable services, asynchronous communication and caching                                                                      |
| CI/CD & Monitoring               | Planned: automated build, tests, deployment, observability and quality gates                                                                            |
| Documentation & Expert Review    | Ongoing; backend documentation updated for Stage 5; final review pending                                                                                |

The planned catalog expansion will target approximately ten European cities, subject to data availability and project scope. Automated import and enrichment should validate source information, prevent duplicates and preserve licensing metadata. The existing city-based relational model is intended to support this expansion.
