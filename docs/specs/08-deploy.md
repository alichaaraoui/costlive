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

**Web** (`web/Dockerfile`): build stage `node:22-alpine` (`npm ci`, `npm run build`); runtime `nginx:alpine` serving `dist/` with SPA fallback. `nginx.conf`:

```nginx
location /api/  { proxy_pass http://api:8080; }
location /hubs/ {
  proxy_pass http://api:8080;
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

No secrets in `appsettings*.json`. Production secrets come from the host's secret store.

## 6. Production (after the prototype)

- Managed Postgres (Azure Database for PostgreSQL or AWS RDS), automated backups, point-in-time restore.
- API and web as containers (Azure Container Apps or AWS ECS/Fargate); HTTPS at the load balancer with WebSocket support; sticky sessions not needed while one API instance runs.
- Migrations: `dotnet ef migrations bundle` artifact, run as a release step before the new API version starts.
- Scaling out: Azure SignalR Service or a Redis backplane, plus project-affinity routing for `ProjectStateStore`.
- CI (GitHub Actions): build, test (with Testcontainers), web build, images pushed on main.
