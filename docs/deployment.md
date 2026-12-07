# ThemeTrail — Deployment and CI/CD

**Status:** containers, Compose stack and CI/CD pipeline implemented and verified locally; production server not yet chosen
(needs the author's decision and payment), so the deploy job is disabled.
**Last updated:** December 7, 2026.

## 1. Runtime architecture

```mermaid
flowchart LR
    U[Browser] -- HTTPS 443 --> W[web: Caddy\nReact build + reverse proxy\nLet's Encrypt]
    W -- /api, /health --> A[api: ASP.NET Core\n:8080, non-root]
    A -- themetrail_app, read-only --> D[(db: PostgreSQL 17\nvolume db-data)]
```

| Service | Image                                                      | Exposed       | Notes                                                                                                                                     |
| ------- | ---------------------------------------------------------- | ------------- | ----------------------------------------------------------------------------------------------------------------------------------------- |
| `web`   | `deploy/web/Dockerfile` (Node 22 build → `caddy:2-alpine`) | 80, 443       | Serves the SPA (`try_files` fallback), proxies `/api/*` and `/health/*`, automatic HTTPS when `SITE_ADDRESS` is a domain                  |
| `api`   | `backend/Dockerfile` (.NET 10 SDK → `aspnet:10.0-alpine`)  | internal only | Runs as the non-root `app` user, `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` so HSTS/scheme work behind Caddy, health check `/health/live` |
| `db`    | `postgres:17-alpine`                                       | internal only | Initialised once from `database/*.sql` in the documented order; the API role password comes from `APP_DB_PASSWORD`                        |

Networks: `frontend` (web ↔ api) and `backend` (api ↔ db); the database is not reachable from `web` or from outside.
The frontend calls the API on the same origin, so no CORS configuration is needed in production.

## 2. Configuration and secrets

All secrets are environment variables in a `.env` file next to `docker-compose.yml` on the server (never committed;
`.gitignore` covers `.env`). Template: [`compose.env.example`](../compose.env.example).

| Variable                  | Purpose                                                                    |
| ------------------------- | -------------------------------------------------------------------------- |
| `POSTGRES_PASSWORD`       | PostgreSQL administrator (`themetrail_admin`) password                     |
| `APP_DB_PASSWORD`         | Password of the read-only API role `themetrail_app`                        |
| `SITE_ADDRESS`            | Public domain (enables Let's Encrypt HTTPS) or `:80` for local HTTP        |
| `ALLOWED_HOSTS`           | ASP.NET Core host filtering (the public domain in production)              |
| `HTTP_PORT`, `HTTPS_PORT` | Published ports (80/443 in production)                                     |
| `IMAGE_TAG`               | Image tag deployed by CI (`sha-<commit>`), used by the production override |

## 3. Run the stack locally

```powershell
Copy-Item compose.env.example .env   # set real passwords; HTTP_PORT=8088 avoids clashes locally
docker compose up -d --build --wait
curl http://localhost:8088/health/ready
curl http://localhost:8088/api/cities
docker compose down -v               # -v also deletes the disposable database volume
```

Verified on December 7, 2026 (Docker 29.10.1): all three containers started, `db` and `api` healthy,
`/health/ready` → `{"status":"Healthy"}`, `/api/cities` returned data from the containerised database,
`/` and the SPA route `/routes/1` → 200, security headers and `X-Correlation-Id` present.
This stack uses its own volume and never touches the author's local PostgreSQL installation.

## 4. CI/CD pipeline (`.github/workflows/ci.yml`)

```mermaid
flowchart LR
    B[Backend quality gate] --> I[Images: build, push to GHCR, Compose smoke test]
    F[Frontend quality gate] --> I
    I --> P[Deploy over SSH\nmain only, when enabled]
    C[CodeQL C# + JS] --> P
```

| Job      | Checks (the job fails if any fails)                                                                                                                                                    |
| -------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Backend  | `Invoke-QualityGate.ps1`: Release build with warnings as errors, `dotnet format`, vulnerable NuGet packages, unit + integration tests (Testcontainers), line and branch coverage ≥ 80% |
| Frontend | ESLint, Prettier, Vitest, production build, `npm audit --omit=dev --audit-level=high`, Playwright e2e (mock API)                                                                       |
| Images   | Builds both images; on `main`/`develop` pushes `sha-<commit>` and `latest`/`develop` tags to GHCR; starts the real Compose stack and checks `/health/ready`, `/api/cities`, `/`        |
| CodeQL   | Static analysis (`security-and-quality` queries) for C# and JavaScript                                                                                                                 |
| Deploy   | Only on `main`, only after all jobs pass, only when the repository variable `DEPLOY_ENABLED=true`: pulls the new images on the server, restarts, verifies the public URL               |

Secrets in CI: `GITHUB_TOKEN` (GHCR push); for deployment `DEPLOY_HOST`, `DEPLOY_USER`, `DEPLOY_SSH_KEY` as repository
secrets and `PUBLIC_URL` as a variable. Application secrets stay in the server's `.env`.

## 5. Server runbook (after a server is chosen)

1. Ubuntu 24.04 LTS, SSH key login only, firewall allowing 22, 80, 443; install Docker Engine + Compose plugin.
2. Create a deploy user in the `docker` group; add its public key; store the private key as `DEPLOY_SSH_KEY`.
3. `git clone https://github.com/Gleeberey/ThemeTrail /opt/themetrail`, create `.env` from `compose.env.example`
   with strong random passwords, the domain in `SITE_ADDRESS` and `ALLOWED_HOSTS`, and `IMAGE_TAG=latest`.
4. Point the domain's A record to the server IP (Caddy then obtains the certificate automatically).
5. `docker compose -f docker-compose.yml -f deploy/docker-compose.prod.yml up -d --wait`.
6. Set `DEPLOY_ENABLED=true` and `PUBLIC_URL`; from then on every green `main` build deploys automatically.
7. Backups: nightly `docker compose exec db pg_dump -U themetrail_admin -Fc themetrail > backup.dump` to off-server storage.

## 6. Hosting options (decision pending — nothing has been bought)

The full target stack (web, API, enrichment service, PostgreSQL, RabbitMQ, Redis, Prometheus, Grafana, Loki,
Alertmanager) needs about 4 GB RAM; 8 GB leaves headroom. Prices below are from third-party comparison sites
found on December 7, 2026 and must be confirmed on the provider's site before ordering.

| Option                               | Resources               | Indicative price   | Pros / cons                                                                                               |
| ------------------------------------ | ----------------------- | ------------------ | --------------------------------------------------------------------------------------------------------- |
| Hetzner Cloud CX22 (DE/FI)           | 2 vCPU, 4 GB, 40 GB SSD | ≈ €4.5 / month     | Hourly billing, simple, EU; 4 GB is tight for the full observability stack                                |
| Hetzner Cloud CX32 / next size       | 4 vCPU, 8 GB, 80 GB SSD | ≈ €8.5 / month     | Comfortable for the full stack; one source reports CX32 no longer orderable (successor type)              |
| Contabo Cloud VPS 10                 | 4 vCPU, 8 GB            | ≈ €4.4–5.5 / month | Most RAM per euro; setup fee / longer terms on some plans; mixed performance reports                      |
| OVHcloud VPS-1                       | 2 vCPU, 4 GB            | ≈ €4.5 / month     | EU, no traffic limits; 4 GB tight                                                                         |
| Oracle Cloud Always Free (Ampere A1) | ARM, 2–4 OCPU, 12–24 GB | €0                 | Free, but reports of the allowance being halved in 2026, capacity often unavailable, account needs a card |

A domain is needed for a trusted HTTPS certificate: a cheap domain (≈ €1–12 / year) or a free DNS name
(e.g. DuckDNS). The recommended choice for the diploma is a Hetzner 8 GB instance or Contabo 8 GB plus a cheap domain.
