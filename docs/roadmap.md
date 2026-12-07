# ThemeTrail Roadmap

Last updated: December 7, 2026.
Status values: **Done** (implemented and verified with evidence), **In progress**, **Blocked** (waiting for an external action), **Planned**.
Percentages are not used: a stage is done only when its evidence exists.

| #   | Stage                                                        | Status                   | Branch                         | Evidence / notes                                                                                                      |
| --- | ------------------------------------------------------------ | ------------------------ | ------------------------------ | --------------------------------------------------------------------------------------------------------------------- |
| —   | Frontend prototype                                           | Done                     | merged to `main`               | 11 Vitest + 2 Playwright tests, expert feedback addressed                                                             |
| —   | Database                                                     | Done                     | merged to `main`               | 34/34 SQL tests, [docs/database.md](database.md)                                                                      |
| 1   | Backend Foundation                                           | Done                     | `feature/backend`              | `2db5525`                                                                                                             |
| 2   | Database Integration (EF Core Database First)                | Done                     | `feature/backend`              | `8644f7c`                                                                                                             |
| 3   | Business Logic & REST API                                    | Done                     | `feature/backend`              | `2c3c3b4`, 60 manual checks                                                                                           |
| 4   | Security & Error Handling                                    | Done                     | `feature/backend`              | `1e0ed60` … `3a8eb7f`, security audit, 56/56 scripted regression                                                      |
| 5   | Backend Testing                                              | Done                     | `feature/backend`              | `d70e8f9`, `fdc88c6`: 74/74 unit, 89/89 integration (Testcontainers), 100% line / 93.9% branch coverage, quality gate |
| 6   | Data Expansion & Enrichment                                  | In progress              | `feature/data-expansion`       | Importer, migration and curated dataset for 10 cities                                                                 |
| 7   | Frontend Integration                                         | In progress              | `feature/frontend-integration` | Real API instead of mocks; mocks kept for tests                                                                       |
| 8   | Interactive Map                                              | Planned                  |                                | Needs coordinates from stage 6                                                                                        |
| 9   | Production Deployment                                        | Planned (needs decision) |                                | Hosting choice and payment require the author's approval                                                              |
| 10  | Microservices, RabbitMQ, Redis                               | Planned                  |                                | Catalog Enrichment service built from the stage 6 importer                                                            |
| 11  | CI/CD, monitoring, logging, tracing, alerting, quality gates | Planned                  |                                | GitHub Actions, GHCR, Prometheus/Grafana, Loki, OpenTelemetry, Alertmanager                                           |
| 12  | Final documentation & expert review                          | Planned                  |                                | Requirements matrix with evidence, defence materials                                                                  |

## Dependencies

```mermaid
flowchart LR
    S5[5 Testing] --> S9[9 Deployment]
    S6[6 Data] --> S8[8 Map]
    S6 --> S10[10 Enrichment service]
    S7[7 Frontend integration] --> S8
    S7 --> S9
    S10 --> S11[11 CI/CD & observability]
    S9 --> S11
    S11 --> S12[12 Final docs]
```
