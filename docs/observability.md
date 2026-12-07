# ThemeTrail — Observability (metrics, logs, traces, alerting)

**Status:** implemented and verified locally on December 7, 2026 (Docker Compose); production use waits for the server.

## 1. Architecture

```mermaid
flowchart LR
    API[themetrail-api\nOpenTelemetry SDK] -- OTLP gRPC --> C[OpenTelemetry Collector]
    C -- http_check /health/ready --> API
    C -- metrics :8889 --> P[Prometheus]
    C -- traces --> T[Tempo]
    C -- logs OTLP --> L[Loki]
    N[node-exporter] --> P
    P -- alerts --> AM[Alertmanager]
    G[Grafana] --> P & L & T
```

| Signal  | Source                                                                                                          | Storage    | Retention |
| ------- | --------------------------------------------------------------------------------------------------------------- | ---------- | --------- |
| Metrics | ASP.NET Core (`http.server.request.duration`), HttpClient, .NET runtime, host (node-exporter), API health probe | Prometheus | 15 days   |
| Logs    | `ILogger` structured logs exported over OTLP (console JSON logs remain)                                         | Loki       | 7 days    |
| Traces  | ASP.NET Core requests, outgoing HTTP, Npgsql database commands                                                  | Tempo      | 7 days    |

The API enables OpenTelemetry only when `OTEL_EXPORTER_OTLP_ENDPOINT` is set
(`backend/ThemeTrail.Api/Observability/TelemetryExtensions.cs`), so local development and the test suites need no collector.
Health-probe requests are excluded from traces.

Every log record carries `trace_id`, `span_id` and the request's `CorrelationId` as Loki structured metadata, so a log line
links to its trace in Tempo (Grafana derived field) and a request can be found by the correlation ID that the client sees in
the `X-Correlation-Id` response header.

## 2. Running

```powershell
# .env must also contain GRAFANA_ADMIN_PASSWORD
docker compose -f docker-compose.yml -f deploy/observability/compose.yml up -d --build --wait
```

| UI           | Address (bound to 127.0.0.1; use an SSH tunnel on a server) |
| ------------ | ----------------------------------------------------------- |
| Grafana      | http://127.0.0.1:3000 (dashboard _ThemeTrail — Overview_)   |
| Prometheus   | http://127.0.0.1:9090                                       |
| Alertmanager | http://127.0.0.1:9093                                       |

Configuration: `deploy/observability/` (collector, Prometheus + alert rules, Alertmanager, Loki, Tempo, Grafana provisioning
and dashboard). Image versions are pinned.

## 3. Dashboard

_ThemeTrail — Overview_: requests per second by status code and by route, latency p50/p95/p99, 5xx error ratio, number of
firing alerts, process CPU and working set, host CPU and memory, recent warnings and errors from Loki. A `service` variable
selects services (ready for the enrichment service).

## 4. Alert rules (`deploy/observability/prometheus/alerts.yml`)

| Alert                   | Condition                                                    | Severity |
| ----------------------- | ------------------------------------------------------------ | -------- |
| `ApiDown`               | `/health/ready` probe not 2xx for 1 minute                   | critical |
| `ApiHealthProbeMissing` | no probe results for 5 minutes (collector or scrape broken)  | warning  |
| `ApiHighErrorRate`      | more than 5% of requests return 5xx for 2 minutes            | critical |
| `ApiHighLatency`        | p95 latency above 1 s for 5 minutes (health probes excluded) | warning  |
| `ScrapeTargetDown`      | any Prometheus target down for 2 minutes                     | critical |
| `HostHighCpu`           | host CPU above 90% for 10 minutes                            | warning  |
| `HostLowMemory`         | less than 10% memory available for 5 minutes                 | warning  |
| `HostLowDisk`           | less than 10% disk space for 10 minutes                      | warning  |

Notifications: Alertmanager groups alerts by name and severity. A Telegram receiver needs a bot token and chat ID from the
author; add it on the server (the token stays in a file outside the repository):

```yaml
receivers:
  - name: default
    telegram_configs:
      - bot_token_file: /etc/alertmanager/telegram_token
        chat_id: <chat id>
```

## 5. Verification (December 7, 2026, local Docker)

| Check             | Evidence                                                                                                                                                                             |
| ----------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| Metrics           | `http_server_request_duration_seconds_*` with `job="themetrail-api"`, `http_route`, `http_response_status_code`; 200 and 404 counts matched the generated traffic; p95 4.75 ms       |
| Dashboard queries | every Prometheus query of the dashboard returned data                                                                                                                                |
| Logs              | Loki query `{service_name="themetrail-api"} \|= "demo-trace-002"` found the request log with `CorrelationId`, `trace_id`, `span_id`                                                  |
| Traces            | Tempo search for `service.name=themetrail-api` returned 40 traces; a `GET api/cities` trace contains the ASP.NET Core span and the child Npgsql span                                 |
| Alerting          | no alerts before the test; API container stopped at 03:39:23 → `ApiDown` firing in Prometheus and active in Alertmanager at 03:42:39; API started at 03:42:47 → resolved by 03:43:25 |

Corrections made during verification: the collector 0.166 rejects `resource_to_telemetry_conversion` (the service name is
now the `job` label); a first "no telemetry" alert gave a false positive at start-up and would react slowly because the
collector keeps serving the last values, so it was replaced by the active `/health/ready` probe.

## 6. Not yet done

- Telegram notification delivery (needs the author's bot token) — until then alerts are visible in Alertmanager and Grafana.
- Tracing across services and RabbitMQ: comes with the enrichment service (stage 10); the correlation ID and W3C trace
  context will be propagated in message headers.
