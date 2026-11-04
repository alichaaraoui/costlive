# Spec 08: Deploy and environments

## 1. Ports

| Service | Dev (host) | Docker Compose (host → container) |
|---|---|---|
| PostgreSQL | 5433 | 5433 → 5432 |
| API | 5080 | 5080 → 8080 |
| Dashboard | 5174 (Vite) | 8080 → 80 (nginx) |

5433 avoids clashing with other local Postgres instances on 5432.

## 2. Development (day to day)

```bash
docker compose up -d db
dotnet run --project src/CostLive.Api                     # migrates + seeds in Development
cd web && npm run dev                                     # proxy /api, /hubs → 5080
dotnet run --project tools/CostLive.FakeRevit -- --loop
```

`.claude/launch.json` (for the preview browser):

```json
{
  "version": "0.0.1",
  "configurations": [
    { "name": "web", "runtimeExecutable": "npm", "runtimeArgs": ["--prefix", "web", "run", "dev"], "port": 5174 }
  ]
}
```

The API and fake driver run as background shell commands; see skill `run-stack`.

## 3. docker-compose.yml

```yaml
services:
  db:
    image: postgres:17-alpine
    environment:
      POSTGRES_DB: costlive
      POSTGRES_USER: costlive
      POSTGRES_PASSWORD: ${POSTGRES_PASSWORD:-costlive_dev}
    ports: ["5433:5432"]
    volumes: [costlive-db:/var/lib/postgresql/data]
    healthcheck:
      test: ["CMD-SHELL", "pg_isready -U costlive -d costlive"]
      interval: 3s
      retries: 20

  api:
    build: { context: ., dockerfile: src/CostLive.Api/Dockerfile }
    environment:
      ASPNETCORE_ENVIRONMENT: Development
      ASPNETCORE_URLS: http://+:8080
      ConnectionStrings__Db: Host=db;Port=5432;Database=costlive;Username=costlive;Password=${POSTGRES_PASSWORD:-costlive_dev}
      Cors__Origins: http://localhost:8080
    ports: ["5080:8080"]
    depends_on: { db: { condition: service_healthy } }

  # M12, optional: docker compose --profile scale up, with REDIS_CONNECTION_STRING=redis:6379 for the api
  redis:
    image: redis:7-alpine
    profiles: [scale]
    ports: ["6380:6379"]

  web:
    build: { context: web }
    ports: ["8080:80"]
    depends_on: [api]

volumes:
  costlive-db:
```

`api` and `web` services are added in M6; M0 has only `db`.

## 4. Images

**API** (`src/CostLive.Api/Dockerfile`): build stage `mcr.microsoft.com/dotnet/sdk:10.0` (restore with only the `.csproj` files copied first, for layer caching; then publish Release); runtime stage `mcr.microsoft.com/dotnet/aspnet:10.0`, non-root user, `EXPOSE 8080`.

**Web** (`web/Dockerfile`): build stage `node:22-alpine` (`npm ci`, `npm run build`); runtime `nginx:alpine` serving `dist/` with SPA fallback. Since M12 the config is `web/nginx.conf.template`, rendered by the image's entrypoint with `API_UPSTREAM` (default `http://api:8080`; on AWS a dead address, because the ALB routes `/api` and `/hubs` to the API itself), plus `web/security-headers.conf` (§9). The essential routing:

```nginx
location /api/  { proxy_pass ${API_UPSTREAM}; }
location /hubs/ {
  proxy_pass ${API_UPSTREAM};
  proxy_http_version 1.1;
  proxy_set_header Upgrade $http_upgrade;
  proxy_set_header Connection "upgrade";
  proxy_read_timeout 3600s;
}
location / { try_files $uri /index.html; }
```

## 5. Environment variables

`.env.example` (committed) → `.env` (ignored):

```
POSTGRES_PASSWORD=costlive_dev
```

No secrets in `appsettings*.json`. Production secrets come from the host's secret store. The one exception is `Auth:Dev:SigningKey` in `appsettings.Development.json`: a development-only key for dev sign-in tokens, never accepted outside Development (spec 04 §6.1).

## 6. Production

- AWS: ECS Fargate (api + web, ARM64) behind an Application Load Balancer + RDS for PostgreSQL 17, defined as the CDK stack `CostLivePilot` in `infra/` (§10). Runbook and costs: `docs/deploy-aws.md`.
- **Sign-in (M11, spec 04 §6).** Outside Development the API refuses to start unless `Auth:Mode=Oidc` and an issuer are set; `Auth:Mode=Dev` (dev sign-in) is refused there. The CDK stack sets `Auth__Mode=Oidc`, `Auth__Authority`, `Auth__ClientId` (+ optional audience / JWKS URL / issuer) from the `authAuthority`… context values, `App__PublicUrl` (and the CORS origin) to the public URL, and the web container's `AUTH_ORIGIN` (CSP `connect-src` for the issuer). WorkOS setup: `docs/deploy-aws.md` §5. nginx logs paths without query strings (SignalR sends `?access_token=`) and masks `/share/…` and `/invite/…` tokens; the API logs request lines at Warning outside Development, so it never writes them either.
- **Database role (M11).** Migration `AccountsAndSharing` creates the NOLOGIN role `costlive_app` and grants it to the migrating admin; the API's tenant connections `SET ROLE costlive_app` so row-level security applies (spec 03 §5). The RDS master user (`costlive_admin`) is not a true superuser (`rds_superuser`) but owns the tables and has CREATEROLE, which is all this needs. `Database__AppRole` empty turns the role switch off (e.g. when the connection string already logs in as a non-owner).
- Migrations: `dotnet CostLive.Api.dll --migrate` (applies pending migrations, never seeds, exits) runs as a one-off ECS task (task definition family `costlive-pilot-migrate`) from the same image, before the api service moves to the new image.
- CI (`.github/workflows/ci.yml`): build + test (Testcontainers Postgres and Redis), web build + test, both Docker images build, `nginx -t` on the rendered config, the CDK app synthesizes and its assertion tests pass (`infra/`, offline). Nothing is pushed or deployed by CI.
- CD (`.github/workflows/deploy.yml`): **manual only** (`workflow_dispatch`). Signs in with GitHub OIDC, creates the stack with zero tasks on the first run, pushes `costlive-{api,web}:<sha>` (linux/arm64) to the stack's ECR repositories, runs the migrate task, `cdk deploy`s the new tags, waits for the services and smoke-tests `/api/health/ready`. Fails fast while the required secret and variables don't exist.

## 7. Scaling out: one owner per project

`ProjectStateStore` is an in-memory cache of every project's priced elements with write-through to Postgres, so two API instances that both write to one project would each keep a diverging copy. M12 keeps that design (it is what makes a delta cost < 50 ms) and adds **project affinity by lease** instead of a shared cache:

| Piece | What it does |
|---|---|
| `Redis:ConnectionString` | Off by default. When set, SignalR uses the Redis backplane (`Microsoft.AspNetCore.SignalR.StackExchangeRedis`, channel prefix `{Redis:KeyPrefix}:signalr`), so `EstimateUpdated`, `ConnectorStatusChanged`, `SelectElements`, heatmaps and budget alerts reach clients on any instance. |
| Owner lease | Key `{prefix}:owner:{projectId}` = instance id, taken with `SET NX PX` (TTL `Redis:OwnerLeaseSeconds`, 30 s), renewed every TTL/3 by `ProjectLeaseRenewer`, deleted only by its holder (Lua compare-and-delete). Released on graceful shutdown and after `Redis:OwnerIdleSeconds` (600 s) without writes. Taking a lease always evicts the local cache first, so state is reloaded from Postgres. |
| Writes | Hub `Hello`, `PushSnapshot`, `PushDelta` (`OwnershipHubFilter`) and REST non-GET under `/api/projects/{id}/…` (`ProjectOwnershipMiddleware`) take the lease or fail: hub → `HubException("… live on another CostLive server instance …")`, REST → `503` + `Retry-After: 5`. The connector reconnects and retries. |
| Reads | `WatchProject`, `RequestHeatmap` and REST GET under `/api/projects/{id}` on a non-owner evict the cached state first, so they always reflect Postgres. Live updates then arrive through the backplane. |
| Forward-only | `RequestSelect`, `ClearHeatmap`, `UnwatchProject` work on any instance (they only address groups). |

Without Redis, `SingleInstanceOwnership` owns everything and none of the filters run: development and the single-replica pilot behave exactly as before M12.

**Pilot stance:** one API task (ECS desired count 1). The lease still matters there, because a rolling deploy (minimum healthy 100 %, maximum 200 %) briefly runs the old and the new task side by side. Redis is optional for the pilot and required before more than one task (the stack forces desired count 1 while `enableRedis = false`, whatever `apiDesiredCount` says). The api target group uses ALB cookie stickiness so SignalR's negotiate and connect requests reach the same task once there are several.

**Known limits (fine for the pilot; revisit before running many replicas):**
- Load balancing is not project-aware: a connector that lands on a non-owner is refused and retries until it lands on the owner (or the owner releases). With N replicas that is about N tries. The fix is a routing layer that hashes `projectId` to a replica, or redirecting the connector to the owner.
- `ConnectionRegistry` (connector online status) is per instance: a dashboard on a non-owner learns status changes from the backplane broadcast, but its initial `WatchProject` status and the REST `connector` field reflect only its own instance.
- `GET /api/projects` (the list) may show a cached total on a non-owner; per-project reads are always fresh.

Tests (`tests/CostLive.Api.Tests/ScaleOutTests.cs`, two API hosts on one Testcontainers Postgres + Redis): readiness includes Redis; a delta on the owner reaches a dashboard on the other instance and that instance's REST read is fresh; a second connector and a REST PATCH on the non-owner are refused (`HubException`, `503`); after the owner releases, the other instance takes the project and continues at the right sequence and revision.

## 8. Observability

- **Logs:** JSON console (one object per line, UTC timestamps, scopes) outside Development; the ECS `awslogs` driver ships them to CloudWatch Logs (`/costlive/pilot/api`, 30-day retention). Development keeps the plain console.
- **Traces and metrics:** OpenTelemetry, exported over OTLP only when `Telemetry:OtlpEndpoint` or the standard `OTEL_EXPORTER_OTLP_ENDPOINT` is set (`OTEL_EXPORTER_OTLP_PROTOCOL` / `Telemetry:OtlpProtocol`: `grpc` default, or `http/protobuf`). Traces: ASP.NET Core (health endpoints excluded), HttpClient, `Microsoft.AspNetCore.SignalR.Server` (one span per hub method), `Npgsql` (every SQL command, EF Core included). Metrics: ASP.NET Core, Kestrel, SignalR connections, rate limiting, runtime, Npgsql, plus meter `CostLive.Api`:

| Instrument | Type | Meaning |
|---|---|---|
| `costlive.deltas.applied` | counter, tag `outcome` (`applied` / `resync` / `error`) | deltas; its rate is deltas per second |
| `costlive.snapshots.applied` | counter, tag `outcome` | snapshots |
| `costlive.pricing.duration` | histogram (ms), tags `kind`, `outcome` | push → re-price, aggregate, persist (excludes coalescing) |
| `costlive.broadcast.lag` | histogram (ms) | estimate computed → `EstimateUpdated` handed to SignalR (includes the coalescing window) |
| `costlive.connectors.connected` | observable up/down counter | connector connections with an accepted Hello on this instance |

- On AWS nothing is exported by default. Set the `otlpEndpoint` context value (deploy.yml: variable `OTLP_ENDPOINT`) to an OpenTelemetry collector or a vendor's OTLP endpoint when traces and metric dashboards are needed; an AWS Distro for OpenTelemetry sidecar forwarding to X-Ray / CloudWatch is the AWS-native option.

## 9. Hardening (independent of auth)

| Concern | Where | Setting |
|---|---|---|
| Rate limits | API, fixed window per client IP | `RateLimiting:Enabled` (default: on outside Development), `RestPermitsPerWindow` 600, `HubConnectsPerWindow` 60 (counts `/hubs/*/negotiate`, i.e. connection attempts), `WindowSeconds` 60. `/api/health*` exempt. Rejection: `429` + `Retry-After`. |
| Body size | API | `Limits:MaxRestBodyBytes` 10 MB (REST, rate-import uploads included), `Limits:MaxHubBodyBytes` 33 MB (hub transports; SignalR messages stay capped at 32 MB). An oversized `Content-Length` is `413` before the body is read. Kestrel header limit 32 KB; no `Server` header. nginx `client_max_body_size 33m`. |
| Client IP / scheme | API `ForwardedHeaders:Enabled`, `ForwardLimit` (1 on AWS) | `X-Forwarded-For` / `-Proto`. On AWS the ALB routes `/api` and `/hubs` straight to the API and appends the address it saw, so the rightmost entry is the real client and anything a client sent to its left is ignored; the api security group admits only the ALB. With Compose, nginx overwrites `X-Forwarded-For` with the address it saw (`real_ip_header`). |
| Security headers | `web/security-headers.conf` | CSP `default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; font-src 'self' data:; connect-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'` (everything, the `/hubs` WebSocket included, is same-origin), `nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy`, `Permissions-Policy`, `COOP`. HSTS (1 year, subdomains) only when `X-Forwarded-Proto: https`. The API adds HSTS outside Development on HTTPS requests. |
| Graceful shutdown | `ShutdownCoordinator` | SIGTERM → readiness turns unhealthy → coalesced `EstimateUpdated` broadcasts are flushed while clients are still connected → Kestrel drains (`Shutdown:TimeoutSeconds`, 20; 25 on AWS with an ECS `stopTimeout` of 30 s) → project leases released. On ECS the ALB first drains the task (deregistration delay 30 s, so no new requests arrive), then ECS sends SIGTERM. |

Health: `/api/health/live` (no dependencies; liveness and startup probes), `/api/health/ready` (`db`, `redis` when configured, `shutdown`; readiness probe), `/api/health` unchanged (spec 04 §2).

## 10. AWS (CDK, `infra/`)

`infra/` is an AWS CDK v2 app in TypeScript with one stack, `CostLivePilot`. Settings are CDK context: `infra/cdk.json` holds the committed pilot defaults (no secrets), `-c key=value` overrides them (deploy.yml passes image tags, sign-in, domain and Redis switches from GitHub variables). `npm run synth` needs no AWS account; `npm test` (vitest + `aws-cdk-lib/assertions`) checks the database settings, the API task count, routing, the idle timeout and the HTTPS listener. CI runs both.

```
client ──HTTPS──► ALB ──/api/*, /hubs/*──► api tasks (:8080) ──► RDS PostgreSQL 17 (isolated subnets)
                   │                            └──────────────► ElastiCache Redis (optional, isolated subnets)
                   └──everything else────────► web tasks (nginx :80, dashboard)
```

| Resource | Pilot setting |
|---|---|
| VPC | 2 AZs; public subnets for the ALB and the tasks, isolated subnets for RDS / Redis; **no NAT gateway** (tasks have public IPs, inbound only from the ALB's security group) |
| Application Load Balancer | **the only public endpoint**: HTTPS on 443 with an ACM certificate for `domainName` (DNS-validated through Route 53 when a hosted zone is given), HTTP 80 redirects; HTTP-only on its own DNS name when no domain is set (smoke tests; OIDC needs HTTPS). Idle timeout 300 s for WebSockets. Rule: `/api/*` and `/hubs/*` → api target group, default → web target group |
| ECS cluster `costlive-pilot`, Fargate ARM64 | Container Insights off; circuit breaker with rollback; rolling deploys (100 % / 200 %) |
| `costlive-pilot-api` service | 0.5 vCPU / 1 GB, port 8080, ALB health check `/api/health/ready`, 1 task (more only with Redis), stickiness cookie, `ASPNETCORE_ENVIRONMENT=Production`, forwarded headers on with `ForwardLimit=1`, `stopTimeout` 30 s |
| `costlive-pilot-web` service | 0.25 vCPU / 0.5 GB, port 80, ALB health check `/`; `API_UPSTREAM` is a dead address (never used: the ALB routes API paths), `AUTH_ORIGIN` from `authAuthority` |
| `costlive-pilot-migrate` task definition | API image with `--migrate`; deploy.yml registers a revision with the new image and runs it once before `cdk deploy` |
| RDS for PostgreSQL 17 | `db.t4g.micro`, 20 GB gp3 auto-growing to 100 GB, **encrypted**, **not publicly accessible**, **automated backups kept 7 days with point-in-time restore** (1–35 configurable), deletion protection, final snapshot on stack deletion, TLS required (`rds.force_ssl` defaults to 1 on PostgreSQL 15+). Only the api security group can connect |
| Secrets Manager | RDS-generated admin credentials (the tasks get only `password`, as `PGPASSWORD`; the connection string in the task definition has no password); with Redis, the AUTH token |
| ElastiCache Redis (`enableRedis`) | `cache.t4g.micro`, one node, TLS + AUTH token, encryption at rest; the API task builds `Redis__ConnectionString` from `REDIS_ENDPOINT` and `REDIS_AUTH_TOKEN` at start (`/bin/sh -c … exec dotnet`, so dotnet stays PID 1 for SIGTERM) |
| ECR `costlive-api`, `costlive-web` | immutable tags (commit sha), scan on push, last 30 images |
| CloudWatch log groups | `/costlive/pilot/{api,web,migrate}`, 30-day retention |
| IAM | task roles without permissions (the app calls no AWS API); execution roles limited to their repository, log group and secrets. The GitHub deploy role (created by hand, `docs/deploy-aws.md` §4) trusts only `repo:alichaaraoui/costlive:environment:pilot` |

Connectors use the public address as both `serverUrl` and `dashboardUrl`: the ALB routes `/hubs/live` and `/api/connector/latest` to the API.

## 11. Connector distribution

`tools/package-connector.sh` (macOS, Linux or Git Bash) builds the add-in for Revit 2025 and 2026 (each against its own `Nice3point.Revit.Api` version) and writes `artifacts/CostLive-Connector-<version>.zip` with `Install-CostLive.ps1` / `Uninstall-CostLive.ps1` (per user, no admin). The update channel is `Connector:*` in API config (spec 06 §13). Code signing, an MSI and the release steps are in `docs/deploy-aws.md` §11.
