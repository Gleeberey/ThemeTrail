# ThemeTrail Progress Log

Newest entries first. Each entry records what was done, the evidence, and what is blocked.

## December 7, 2026 (after the restart)

### Stage 5 — Backend Testing: done

- Docker engine available (29.10.1). First integration run: 86 passed, 1 failed, 1 skipped.
  - Failed `ErrorBody_HasMessageTraceIdAndCorrelationId`: test read the response stream twice (test defect) — fixed.
  - Skipped 413 test: TestServer ignores Kestrel `MaxRequestBodySize`; now runs against real Kestrel
    (`WebApplicationFactory.UseKestrel`), plus an under-limit test.
- Coverage measurement defect found and fixed: excluding `CompilerGeneratedAttribute` removed all async method
  bodies and iterators, so three classes were missing from the report.
- Final: unit 74/74, integration 89/89 (0 skipped); merged coverage 100% line (547/547), 93.9% branch (77/82),
  100% method (39/39) over 16 classes.
- `backend/scripts/Invoke-QualityGate.ps1` (Release build with warnings as errors, `dotnet format`, vulnerable
  packages, tests, line and branch coverage ≥ 80%) — PASSED.
- Commits `d70e8f9`, `fdc88c6` on `feature/backend` (pushed) and merged into `feature/frontend-integration`.
- Official EHU Backend requirements page re-read through the browser; requirements matrix updated.

## December 7, 2026 (before the restart)

### Done

- Stage 4 completed: security hardening (`b39fb44`), scripted regression (`dd48226`, 56/56 after `3a8eb7f`),
  documentation (`e382fc0`), editor diagnostics and quality fixes (`3a8eb7f`: `.http` variable name,
  NUL in search returned 500 → now 400, Prettier line endings).
- Stage 5 (part): solution `backend/ThemeTrail.slnx`, 74/74 unit tests, coverage tooling
  (`coverage.runsettings`, ReportGenerator, `Invoke-Coverage.ps1`) — `312fc7f`; integration tests written (`1ca778e`).
- Docker Desktop installed; WSL and the Virtual Machine Platform Windows feature enabled.

### Blocked (needs the author)

- **Windows restart**: the Virtual Machine Platform feature becomes active only after a full restart
  (use "Restart", not "Shut down", because Fast Startup does not reload the kernel). Until then the Docker engine
  does not start and integration tests cannot run.
- **Requirements site** (GitHub Pages) requires a GitHub login; it can be read through the browser extension
  or exported pages.
- **Production hosting** choice and payment.

### Stop point before the Windows restart

| Branch / location                                                     | Last commit              | State                                                                      |
| --------------------------------------------------------------------- | ------------------------ | -------------------------------------------------------------------------- |
| `feature/backend`                                                     | `1ca778e` (pushed)       | Clean. Integration tests committed but **not yet executed**                |
| `feature/frontend-integration` in `C:\Users\glebp\ThemeTrail`         | `ac4060f` (pushed, docs) | **Uncommitted stage 7 work in progress** (24 changed/new files, see below) |
| `feature/data-expansion` in worktree `C:\Users\glebp\ThemeTrail-data` | `6615323` (pushed)       | Clean. Research notes in `data/curation/research-notes.md`                 |

Stage 7 work in progress (not committed because it is not verified yet):

- Done, lint-clean: API client with Problem Details parsing (`src/services/apiClient.js`), service functions
  (`routeService.js`), `useApiQuery` hook with request cancellation, Vite proxy to `https://localhost:7025`,
  `.env.example`, MSW opt-in only (`VITE_USE_MOCK_API=true`) with real-contract handlers and fixtures,
  city selector in the header, catalog with theme filter / debounced search / sort synced to the URL,
  route page by real `routeId`, loading/error/not-found states, accessible place dialog.
- Last results: `eslint src vite.config.js` clean; `vite build` succeeds; Vitest **9/11** (the two failing tests are
  old tests not yet updated to the new route path and sort values); Playwright not run.
- Remaining: `RoutePlannerForm` → POST recommendations; Vitest setup with `msw/node` and updated/new tests;
  Playwright scenarios against the real API; check that the mock chunk is not emitted in production builds;
  ESLint ignore for `backend/TestResults/` (the generated coverage report is linted at the repo root);
  `docs/frontend.md`.

Stage 6 remaining: everything listed in `data/curation/research-notes.md` (dataset, migration, importer, tests).

### Next steps after the restart

1. Start Docker Desktop, confirm `docker info`, run the integration tests and the merged coverage
   (`backend/scripts/Invoke-Coverage.ps1 -MinimumLineCoverage 70`), fix failures, commit on `feature/backend`.
2. Finish and verify stage 7, then commit on `feature/frontend-integration`.
3. Continue stage 6 in the `ThemeTrail-data` worktree.
