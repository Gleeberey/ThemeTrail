# ThemeTrail — context for AI-assisted development sessions

ThemeTrail is an EHU (European Humanities University, Informatics) diploma project by Hleb Hramiaka:
a web application for discovering thematic walking routes in European cities.
This file keeps the working context between development sessions. The author remains responsible
for the project and must be able to explain every part of it; see [docs/ai-usage.md](docs/ai-usage.md).

## Where things are

| Area                                                                  | Location                                                             | Docs                                 |
| --------------------------------------------------------------------- | -------------------------------------------------------------------- | ------------------------------------ |
| Frontend (React 19, Vite, React Router, Zustand, MSW for tests)       | `src/`, `e2e/`                                                       | [docs/frontend.md](docs/frontend.md) |
| Backend API (ASP.NET Core .NET 10, EF Core 10 Database First, Npgsql) | `backend/ThemeTrail.Api/`                                            | [docs/backend.md](docs/backend.md)   |
| Backend tests (xUnit, NSubstitute, Testcontainers)                    | `backend/tests/`                                                     | [docs/backend.md](docs/backend.md)   |
| Database (PostgreSQL 17, SQL source of truth)                         | `database/`                                                          | [docs/database.md](docs/database.md) |
| Roadmap / progress / requirements                                     | `docs/roadmap.md`, `docs/progress.md`, `docs/requirements-matrix.md` |                                      |

## Commands (run from the repository root, Windows PowerShell)

```powershell
# Backend
dotnet build backend/ThemeTrail.slnx
dotnet run --project backend/ThemeTrail.Api/ThemeTrail.Api.csproj --launch-profile https   # https://localhost:7025
dotnet test backend/tests/ThemeTrail.Api.UnitTests
dotnet test backend/tests/ThemeTrail.Api.IntegrationTests        # needs Docker (Testcontainers)
powershell -NoProfile -ExecutionPolicy Bypass -File backend/scripts/Invoke-Coverage.ps1 -MinimumLineCoverage 70
powershell -NoProfile -ExecutionPolicy Bypass -File backend/scripts/Invoke-RegressionChecks.ps1  # API must be running

# Frontend
npm.cmd install
npm.cmd run dev            # http://localhost:5173
npx.cmd eslint .
npx.cmd prettier --check .
npx.cmd vitest run
npx.cmd playwright test
```

## Rules

- Communicate with the author in Russian; code, comments, docs, commits and PRs in English; UI strings in Russian.
- Never read, print or commit secrets. The API connection string lives in User Secrets locally
  (`ConnectionStrings:ThemeTrailDatabase`) and in environment variables in production. Do not run `dotnet user-secrets list`.
- The author's local database `themetrail` is working data: do not modify it without a backup and explicit agreement.
  Tests use disposable Testcontainers databases. Do not re-run `schema.sql`/`seed.sql` on it.
- The database schema is defined by SQL (Database First). Schema changes go into versioned scripts in
  `database/migrations/` with tests, then the EF model is re-scaffolded.
- The API connects with the read-only role `themetrail_app`; writes (imports) use a separate least-privilege role.
- Stop the running API (`Ctrl+C` or `Stop-Process -Name ThemeTrail.Api`) before building, otherwise the build fails with MSB3026/MSB3027.
- Do not claim a test passed, a build succeeded or a criterion is met without real output as evidence.
  Distinguish manual checks, scripted regression, automated tests and measured coverage.

## Git workflow

- `main` stable, `develop` integration, `feature/*` work branches (created from the current base).
- Small logical commits with professional English messages; no tool advertising or co-author trailers.
- Merges into `develop` and `main` only after the author agrees. Never rewrite published history.
