# ThemeTrail — Backend Documentation

## 1. Overview

The ThemeTrail backend provides a REST API for retrieving
thematic walking routes, cities, themes, and places.

The backend is being developed using ASP.NET Core Web API
and integrates with the existing PostgreSQL database.

## 2. Technology Stack

| Technology | Version |
|---|---|
| .NET SDK | 10.0.404 |
| ASP.NET Core | 10.0 |
| Entity Framework Core | 10.0.15 |
| EF Core CLI | 10.0.15 |
| Npgsql EF Core Provider | 10.0.4 |
| PostgreSQL | 17 |
| ASP.NET Core OpenAPI | 10.0.15 |

## 3. Application Architecture

The initial backend implementation follows a layered architecture:

- Controllers — HTTP request handling.
- Services — application logic and data retrieval.
- DTOs — API data transfer contracts.
- Data — Entity Framework Core database context.
- Models — database entity classes.

Dependency injection is used to register the database context
and application services.

```mermaid
flowchart TD
    Client[HTTP Client]
    Controller[CitiesController]
    Service[CityService]
    Context[ThemeTrailDbContext]
    Provider[Npgsql]
    Database[(PostgreSQL)]

    Client --> Controller
    Controller --> Service
    Service --> Context
    Context --> Provider
    Provider --> Database
```

## 4. Database Integration

The backend uses a Database First approach.

Entity Framework Core reverse engineering was used to generate
entity models from the existing PostgreSQL schema.

The following tables are mapped:

- cities
- themes
- routes
- places
- route_places

The existing SQL scripts remain the source of truth
for database schema management.

No EF Core migrations have been applied.

## 5. Security and Configuration

The backend connects to PostgreSQL using the restricted
application role `themetrail_app`.

This role has read-only access to the application catalog.

The database connection string is stored outside the Git
repository using ASP.NET Core User Secrets for local development.

Production secret management will be configured during deployment.

## 6. Implemented API Endpoints

| Method | Endpoint | Description | Status |
|---|---|---|---|
| GET | /api/cities | Retrieve all cities | Implemented |
| GET | /openapi/v1.json | OpenAPI specification | Development only |

### 6.1. Get All Cities

Request:

```http
GET /api/cities
Accept: application/json
```

Example response:

```json
[
  {
    "id": 1,
    "name": "Vilnius",
    "countryCode": "LT"
  }
]
```

The endpoint retrieves real PostgreSQL data using
an asynchronous, read-only Entity Framework Core query.

The query uses projection, ordering, and AsNoTracking.

## 7. Verification Results

Date: December 6, 2026.

| Verification | Result |
|---|---|
| Backend compilation | Passed |
| ASP.NET Core startup | Passed |
| OpenAPI generation (initial template) | Passed |
| PostgreSQL reverse engineering | Passed |
| Database model compilation | Passed |
| Database connectivity | Passed |
| GET /api/cities | HTTP 200 OK |
| JSON response validation | Passed |
| SQL query execution | Passed |
| NuGet vulnerability audit | No known vulnerable packages detected |

The following SQL query was observed in the application logs:

```sql
SELECT c.id, c.name, c.country_code
FROM cities AS c
ORDER BY c.name;
```

Observed SQL command execution time: 12 ms.

These results represent initial manual verification,
not automated backend test coverage or performance benchmarking.

## 8. Current Limitations and Next Steps

- Implement theme and route endpoints.
- Extend application business logic.
- Implement input validation and global error handling.
- Configure structured logging.
- Add interactive API documentation.
- Implement automated backend tests and coverage reporting.
- Integrate the existing React frontend with the real API.
- Configure production deployment and CI/CD.
- Implement advanced backend requirements.
