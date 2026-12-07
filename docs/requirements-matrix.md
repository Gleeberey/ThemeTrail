# EHU Backend Requirements Matrix

Last updated: December 7, 2026.

The criteria are taken from the official EHU Diploma Project Knowledge Base, Backend page
(`04-technical-requirements/04c-backend/backend/`), re-read on December 7, 2026. Status values:
**Met** (implemented and evidenced), **Partial**, **Not met**. A criterion is not marked as met without evidence.

## Minimum requirements (passing grade)

| #   | Criterion                | Status                | Implementation                                                            | Evidence                                                                                         |
| --- | ------------------------ | --------------------- | ------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------ |
| 1   | Modern framework         | Met                   | ASP.NET Core Web API, .NET 10                                             | `backend/ThemeTrail.Api/ThemeTrail.Api.csproj`; clean build (0 warnings)                         |
| 2   | Data state management    | Met                   | PostgreSQL 17, 3NF schema, constraints, triggers, views                   | `database/`, 34/34 SQL tests ([database.md](database.md))                                        |
| 3   | ORM                      | Met                   | EF Core 10 + Npgsql, Database First, no-tracking DTO projections          | `Data/ThemeTrailDbContext.cs`, `Services/*`                                                      |
| 4   | Application architecture | Met                   | Controllers → service interfaces → EF Core → PostgreSQL; DTOs; middleware | [backend.md §3](backend.md)                                                                      |
| 5   | SOLID                    | Partial               | Interfaces + DI, single-responsibility services, middleware separation    | Formal SOLID review not yet written                                                              |
| 6   | API description          | Met (with known gaps) | OpenAPI 3.1.1 + Scalar (Development)                                      | `/openapi/v1.json`; extra Problem Details fields not in schema ([backend.md §11](backend.md))    |
| 7   | Global error handling    | Met                   | `IExceptionHandler` + Problem Details + status code pages                 | Unit tests (`GlobalExceptionHandlerTests`), regression checks                                    |
| 8   | Structured logging       | Met                   | JSON console logs, request logging, correlation ID                        | Unit tests (`RequestLoggingMiddlewareTests`, `CorrelationIdMiddlewareTests`)                     |
| 9   | Test coverage ≥ 70%      | Met                   | 74 unit + 89 integration tests (xUnit, Testcontainers PostgreSQL 17)      | Merged coverage 100% line / 93.9% branch, `Invoke-Coverage.ps1` ([backend.md §13.6](backend.md)) |
| 10  | Production deployment    | Not met               | —                                                                         | Hosting decision pending                                                                         |

## Additional requirements

| Requirement                                 | Status                                 | Evidence                                                                                      |
| ------------------------------------------- | -------------------------------------- | --------------------------------------------------------------------------------------------- |
| No paid libraries restricting verification  | Met                                    | All packages are open source (MIT/Apache/BSD/PostgreSQL)                                      |
| Dependency vulnerability check              | Met (Dec 7, 2026)                      | NuGet audit incl. transitive, `npm audit --omit=dev`: no known vulnerabilities                |
| Git history                                 | Met                                    | Feature branches, pull requests, descriptive commits                                          |
| JSON as the main format                     | Met                                    | All endpoints, `application/problem+json` errors                                              |
| Secrets outside the repository              | Met                                    | User Secrets / environment variables; history search ([backend.md §10.3](backend.md))         |
| Real API instead of static JSON             | Met (backend) / In progress (frontend) | Frontend integration stage 7                                                                  |
| Automatic deployment from the repository    | Not met                                | Stage 9/11: Compose + GitHub Actions deploy                                                   |
| Input validation, correct HTTP status codes | Met                                    | Data annotations + `IValidatableObject`; 400/404/405/413/415/500 covered by integration tests |
| Modularity                                  | Met                                    | Layered API, separate test projects                                                           |

## Maximum requirements (10 points)

| Criterion                                                 | Status  | Plan                                                                                                                                                                            |
| --------------------------------------------------------- | ------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| CI/CD (build, tests, Docker image, registry, auto deploy) | Not met | GitHub Actions + GHCR (stage 11)                                                                                                                                                |
| Microservice architecture                                 | Not met | Catalog Enrichment service (stage 10)                                                                                                                                           |
| Asynchronous communication                                | Not met | RabbitMQ between API and enrichment service                                                                                                                                     |
| Caching                                                   | Not met | Redis for catalog responses with invalidation after imports                                                                                                                     |
| System monitoring                                         | Not met | Prometheus + Grafana                                                                                                                                                            |
| Centralized log management                                | Not met | Loki                                                                                                                                                                            |
| Request tracing between services                          | Partial | Correlation ID within the API; OpenTelemetry across services planned                                                                                                            |
| Alerting                                                  | Not met | Alertmanager                                                                                                                                                                    |
| Quality gates                                             | Partial | `Invoke-QualityGate.ps1`: warnings-as-errors build, format, vulnerable packages, tests, line/branch coverage ≥ 80%; CI enforcement and static analysis (SonarQube-like) planned |
