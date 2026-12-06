# ThemeTrail — Backend Documentation

**Status:** Core business logic and REST API implemented; manual verification completed.
**Last updated:** December 6, 2026.

## 1. Overview

ThemeTrail is an application for discovering thematic walking routes. Its backend provides a REST API for retrieving cities, themes, routes and places, searching and filtering the route catalog, and generating recommendations based on ordered user preferences.

The backend is implemented using ASP.NET Core Web API and Entity Framework Core with an existing PostgreSQL database. Vilnius is the pilot city. The data model and API support city-based filtering so that the catalog can be expanded without creating separate controllers for each city.

The current API is read-only with respect to the database, including the recommendation operation. The React frontend currently uses its mock API; integration with the real backend is a subsequent development stage.

## 2. Technology Stack

| Technology | Version / purpose |
|---|---|
| .NET SDK | 10.0.404 |
| ASP.NET Core Web API | 10.0 |
| Entity Framework Core | 10.0.15 |
| EF Core CLI | 10.0.15 |
| Npgsql EF Core Provider | 10.0.4 |
| PostgreSQL | 17 |
| ASP.NET Core OpenAPI | 10.0.15 |
| ASP.NET Core User Secrets | Local connection-string storage |

## 3. Application Architecture

The backend follows a layered architecture within a single ASP.NET Core application.

| Layer | Responsibility |
|---|---|
| Controllers | HTTP request handling, response status codes and model validation |
| Services | Application logic, database queries, filtering and recommendation ranking |
| DTOs | Explicit API request and response contracts |
| Data | Entity Framework Core database context and relational mappings |
| Models | Entity classes generated from the existing PostgreSQL schema |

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
│   └── ThemeTrail.Api/
│       ├── Controllers/
│       │   ├── CitiesController.cs
│       │   ├── ThemesController.cs
│       │   ├── RoutesController.cs
│       │   ├── PlacesController.cs
│       │   └── RecommendationsController.cs
│       ├── DTOs/
│       │   ├── CityDto.cs
│       │   ├── ThemeDto.cs
│       │   ├── RouteDto.cs
│       │   ├── PlaceDto.cs
│       │   ├── RouteQueryParameters.cs
│       │   └── RecommendationRequestDto.cs
│       ├── Data/
│       │   └── ThemeTrailDbContext.cs
│       ├── Models/
│       │   ├── City.cs
│       │   ├── Theme.cs
│       │   ├── Route.cs
│       │   ├── Place.cs
│       │   └── RoutePlace.cs
│       ├── Services/
│       │   ├── CityService.cs
│       │   ├── ThemeService.cs
│       │   ├── RouteService.cs
│       │   ├── PlaceService.cs
│       │   └── RecommendationService.cs
│       ├── Program.cs
│       ├── ThemeTrail.Api.csproj
│       └── ThemeTrail.Api.http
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

| Table | Responsibility |
|---|---|
| cities | Supported cities |
| themes | Thematic categories |
| routes | Walking routes associated with a city and theme |
| places | Points of interest associated with a city |
| route_places | Route-place associations and visiting order |

The existing SQL scripts remain the source of truth for schema management. No EF Core migrations have been applied. The API does not create, drop or reseed the database on startup. See [Database Documentation](database.md) for database-specific details.

### 4.2. Relationships and Queries

A city can contain multiple routes and places. A theme can be associated with multiple routes. Routes and places have a many-to-many relationship represented by route_places, which also stores visit_order.

Read-only queries use AsNoTracking, asynchronous execution, cancellation tokens and DTO projection. Filtering and ordering are applied to entity queries before DTO projection. This avoids the LINQ translation issue encountered during the initial Themes API implementation.

Route responses include associated places ordered by visit_order. The application does not require the client to reconstruct route-place relationships manually.

### 4.3. Current Dataset

| Entity | Records |
|---|---:|
| Cities | 1 |
| Themes | 3 |
| Routes | 3 |
| Places | 12 |
| Route-place associations | 12 |
| **Total** | **31** |

| Route ID | Theme slug | Number of places | Visiting order |
|---:|---|---:|---|
| 1 | history | 4 | 1, 2, 3, 4 |
| 2 | architecture | 4 | 1, 2, 3, 4 |
| 3 | heritage | 4 | 1, 2, 3, 4 |

Vilnius is the initial pilot city. These identifiers and counts describe the current seed dataset, not permanent limits or assumptions of the API.

## 5. Security and Configuration

The backend connects to PostgreSQL using the restricted application role `themetrail_app`, which has read-only access to the application catalog. Administrative database operations are kept separate from normal API operations.

The connection string is stored outside Git using ASP.NET Core User Secrets for local development. The configuration key is `ConnectionStrings:ThemeTrailDatabase`. User Secrets are intended for development and are not an encrypted production secret store. Production credentials will be configured through environment variables or a suitable deployment secret store (for example, `ConnectionStrings__ThemeTrailDatabase`).

The application validates route parameters, query parameters and recommendation request bodies using ASP.NET Core model validation and Data Annotations. Recommendation requests also implement IValidatableObject for collection-level validation.

The current API does not implement user accounts, authentication or persisted user preferences. Centralized exception handling and structured application logging are planned for the next backend stage. The local HTTP development configuration is not a production security configuration.

## 6. REST API Reference

**Local base URL:** `http://localhost:5198`

The following eight business endpoints have been manually verified. Request and response bodies use JSON where applicable.

| Method | Endpoint | Description |
|---|---|---|
| GET | `/api/cities` | Retrieve all cities |
| GET | `/api/themes` | Retrieve all themes |
| GET | `/api/themes/{slug}` | Retrieve a theme by slug |
| GET | `/api/routes` | Retrieve, search, filter and sort routes |
| GET | `/api/routes/{id}` | Retrieve a route and its ordered places |
| GET | `/api/places` | Retrieve all places |
| GET | `/api/places/{id}` | Retrieve a place by ID |
| POST | `/api/routes/recommendations` | Generate ranked route recommendations |

The OpenAPI specification is configured at `/openapi/v1.json` in the Development environment. Initial OpenAPI generation was verified during project setup; the expanded specification should be checked again after the API changes. Interactive API documentation is not yet implemented.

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

| Field | Description |
|---|---|
| id, slug | Route identifiers |
| cityId, cityName | Associated city |
| themeId, themeSlug | Associated theme |
| title, subtitle, description | Route content |
| icon, imageUrl | Presentation metadata |
| durationMinutes | Optional route duration |
| places | Ordered collection of associated places |

Each nested place contains `id`, `name`, `description`, `address`, `imageUrl`, `imageAlt`, `latitude`, `longitude` and `visitOrder`.

### 6.4. Places

```http
GET /api/places/1
Accept: application/json
```

Verified response:

```json
{
  "id": 1,
  "cityId": 1,
  "cityName": "Vilnius",
  "name": "Кафедральный собор",
  "description": "Сердце Вильнюса. Белоснежный собор у подножия Замковой горы хранит историю великих князей Литвы.",
  "address": "Katedros aikštė 1",
  "latitude": null,
  "longitude": null,
  "imageUrl": "https://images.unsplash.com/photo-1667743350028-e0a17093d7e4?auto=format&fit=crop&w=700&q=85",
  "imageAlt": "Кафедральная площадь и колокольня Вильнюса",
  "sourceUrl": null
}
```

Image URLs are current seed data and have not yet been verified for subject accuracy or licensing.

## 7. Business Logic

### 7.1. Searching, Filtering and Sorting

`GET /api/routes` supports the following optional query parameters:

| Parameter | Validation / accepted values | Purpose |
|---|---|---|
| cityId | Positive integer | Filter by city |
| themeId | Positive integer | Filter by theme |
| search | Maximum 200 characters | Case-insensitive substring search |
| sort | `id`, `title`, `title-desc`; default `id` | Sort routes |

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

| Request field | Validation |
|---|---|
| cityId | Positive integer |
| preferredThemeIds | 1–10 unique positive integer IDs |
| limit | 1–20; default 5 |

The algorithm performs the following steps:

1. Retrieve routes for the requested city using IRouteService.
2. Exclude routes whose theme is not in the preference list.
3. Assign a one-based preference rank according to the theme's position in the input list.
4. Sort by preference rank, using route ID as a deterministic secondary ordering key.
5. Apply the requested result limit.
6. Return RecommendedRouteDto objects containing `preferenceRank` and the complete `route` DTO.

For the example above, the verified ranking is:

| Preference rank | Route ID | Route title |
|---:|---:|---|
| 1 | 2 | Архитектура XX века |
| 2 | 1 | Исторический Вильнюс |

If a preference does not match any available route, the remaining routes retain their original preference ranks. A nonexistent positive city ID or a preference list with no matching routes returns HTTP 200 with an empty array.

Ranking is implemented in the separate RankRoutes method, allowing the algorithm to be unit tested without a database connection. City filtering occurs in PostgreSQL; ranking and limiting occur in application memory. The current solution is suitable for the small pilot dataset but may require optimization as the catalog grows.

The recommendation endpoint uses POST to accept a structured JSON request; it does not persist preferences or modify database records. Recommendations are deterministic, not machine-learning based.

## 8. Input Validation and HTTP Responses

| HTTP status | Current behavior |
|---|---|
| 200 OK | Successful retrieval or recommendation; collection queries may return an empty array |
| 400 Bad Request | Invalid validated parameters or recommendation input |
| 404 Not Found | Requested individual resource is absent, or no endpoint matches the URL |

Theme slug length is limited to 100 characters. Numeric route and place IDs must be positive; nonnumeric detail paths do not match the integer route constraint.

Missing-resource responses currently use a simple JSON message, for example:

```json
{
  "message": "Route not found"
}
```

ASP.NET Core model validation returns a validation problem response (`application/problem+json`) containing a status, errors and a trace ID. A unified error contract for unexpected exceptions and other error responses remains planned.

## 9. Local Development and Reproduction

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
dotnet run --project backend/ThemeTrail.Api/ThemeTrail.Api.csproj
```

In a second terminal, send a smoke-test request:

```powershell
curl.exe -i http://localhost:5198/api/cities
```

Additional request examples are stored in [ThemeTrail.Api.http](../backend/ThemeTrail.Api/ThemeTrail.Api.http). Stop the running backend with Ctrl+C before rebuilding to avoid Windows executable-file locking errors. The local HTTP profile may emit an HTTPS redirection warning; deployment HTTPS configuration remains pending.

## 10. Verification Results

**Verification date:** December 6, 2026.

### 10.1. Infrastructure and Database Verification

| Verification | Result |
|---|---|
| Backend compilation | Passed |
| ASP.NET Core startup | Passed |
| Initial OpenAPI generation | Passed |
| PostgreSQL reverse engineering | Passed |
| Database model compilation | Passed |
| Database connectivity | Passed |
| SQL query execution | Passed |
| UTF-8 data retrieval | Passed for verified catalog responses |
| Initial NuGet vulnerability audit | No known vulnerable packages detected by the configured audit sources |

The following SQL query was observed in the application logs during the initial Cities API verification:

```sql
SELECT c.id, c.name, c.country_code
FROM cities AS c
ORDER BY c.name;
```

Observed database command execution time: 12 ms. This is a single observation, not a performance benchmark.

### 10.2. Manual Functional Testing

| Component | Passed | Planned checks |
|---|---:|---:|
| Cities API | 1 | 1 |
| Themes API | 6 | 6 |
| Routes API | 10 | 10 |
| Places API | 8 | 8 |
| Search, filtering and sorting | 20 | 20 |
| Recommendation API | 15 | 15 |
| **Total** | **60** | **60** |

All eight business endpoints were verified with HTTP requests. The totals describe the agreed manual check plan after corrective changes; repeated requests and earlier failed attempts are not counted as separate planned checks.

### 10.3. Selected Verified Scenarios

| Scenario | Observed result |
|---|---|
| Retrieve all routes | 3 routes, each containing 4 places |
| Retrieve all places | 12 places |
| Route visiting order | 1, 2, 3, 4 for each route |
| Filter by city 1 | 3 matching routes |
| Filter by theme 2 | Architecture route |
| Combine city 1 and theme 3 | Heritage route |
| Search `собор` and `СОБОР` | History route in both cases |
| Search `синагога` | Heritage route |
| Search literal `%` or `_` | Empty array, HTTP 200 |
| Sort by title | Route IDs 2, 3, 1 |
| Sort by descending title | Route IDs 1, 3, 2 |
| Invalid search, sort or numeric parameters | HTTP 400 |
| Nonexistent route, theme or place | HTTP 404 |
| Preferences `[2, 1]` | Route IDs 2, 1 |
| Preferences `[1, 2]` | Route IDs 1, 2 |
| Preferences `[3, 2, 1]`, limit 1 | Route ID 3 |
| Preferences `[99999, 2]` | Route ID 2, preference rank 2 |
| Unknown city or unmatched theme preferences | Empty result, HTTP 200 |
| Empty, duplicate or invalid preferences | HTTP 400 |

The recommendation validation checks confirmed HTTP status codes. The individual validation error bodies were not captured in the provided recommendation test output.

### 10.4. Issues Identified and Resolved

| Issue | Resolution |
|---|---|
| C# Route type name conflict during initial scaffolding | Explicit entity type alias |
| LINQ translation error in the initial Themes API (HTTP 500) | Filter and order database entities before constructing DTOs; subsequent six checks passed |
| Windows build error MSB3027/MSB3021 | Stop the running API process before rebuilding; subsequent build passed |
| Garbled Cyrillic in an earlier PowerShell file display | Live API responses confirmed correct Russian text and Lithuanian characters for the verified records; no database encoding changes were needed |

These verification results are manual functional checks, not automated unit or integration test results. They do not establish code coverage, load capacity or production readiness.

## 11. Current Limitations

- The catalog currently contains only Vilnius. Multi-city filtering has been implemented, but actual cross-city isolation requires verification with additional city data.
- Geographic coordinates, route durations and source URLs are not populated in the current dataset.
- Existing seed images and information sources require verification for accuracy and licensing.
- User preferences are not persisted; the recommendation algorithm is deterministic and ranks city routes in memory.
- Catalog pagination has not been implemented.
- The API error contract is not yet unified; centralized exception handling and structured application logging are pending.
- Automated backend tests, code coverage and expanded OpenAPI verification remain pending.
- The React frontend still uses the mock API. Its existing index-based navigation and response mapping need adaptation to the real theme and route contracts.
- Production deployment, HTTPS configuration, production secret management, CI/CD and monitoring remain pending.

## 12. Development Roadmap

| Stage | Status |
|---|---|
| Backend Foundation | Completed |
| Database Integration | Completed |
| Business Logic & REST API | Implementation and manual verification completed; Git publication of this milestone pending at documentation time |
| Security & Error Handling | Next stage |
| Backend Testing | Planned: unit tests, integration tests and coverage reporting |
| Data Expansion & Enrichment | Planned: additional cities, routes, coordinates, verified images and source metadata |
| Frontend Integration | Planned: replace mock requests with real API calls and adapt navigation and DTO mapping |
| Interactive Map | Planned |
| Production Deployment | Planned |
| Advanced Backend & Microservices | Planned: independently deployable services, asynchronous communication and caching |
| CI/CD & Monitoring | Planned: automated build, tests, deployment, observability and quality gates |
| Documentation & Expert Review | Ongoing; final review pending |

The planned catalog expansion will target approximately ten European cities, subject to data availability and project scope. Automated import and enrichment should validate source information, prevent duplicates and preserve licensing metadata. The existing city-based relational model is intended to support this expansion.
