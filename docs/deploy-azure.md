# Deploying CostLive to Azure

Pilot deployment: Azure Container Apps (web + api), Azure Database for PostgreSQL Flexible Server, Key Vault, Log Analytics + Application Insights, optional Azure Cache for Redis. Everything is in `infra/main.bicep`; `.github/workflows/deploy.yml` builds the images, migrates and deploys. Design: spec 08 §6–11.

> **Blocked on M11.** The API refuses to start outside Development until authentication exists (spec 04 §6). You can do steps 1–4 now; the first deploy that serves traffic happens after M11 lands. Until then a deploy run creates the infrastructure but its smoke test fails because the API never becomes ready.

## 1. What you need

- An Azure subscription (pay-as-you-go is fine) where you are **Owner** (the deploy creates a role assignment).
- The Azure CLI (`brew install azure-cli`), then `az login` and `az bicep install`.
- Admin rights on the GitHub repo `alichaaraoui/costlive`.
- WorkOS account (M11) before the first real deploy.

## 2. Pick names

| Thing | Value used below |
|---|---|
| Region | `eastus2` (any region with Container Apps and Postgres Flexible Server) |
| Resource group | `costlive-pilot` |
| Subscription id | `az account show --query id -o tsv` → `<SUBSCRIPTION_ID>` |
| Tenant id | `az account show --query tenantId -o tsv` → `<TENANT_ID>` |

## 3. One-time Azure setup

```bash
az account set --subscription <SUBSCRIPTION_ID>

# Resource providers (once per subscription; takes a few minutes)
for ns in Microsoft.App Microsoft.DBforPostgreSQL Microsoft.Cache Microsoft.KeyVault \
          Microsoft.OperationalInsights Microsoft.Insights Microsoft.ManagedIdentity; do
  az provider register --namespace $ns
done

az group create -n costlive-pilot -l eastus2

# Identity GitHub Actions signs in as (OIDC: no client secret stored anywhere)
appId=$(az ad app create --display-name costlive-github-deploy --query appId -o tsv)
az ad sp create --id "$appId"
rg=$(az group show -n costlive-pilot --query id -o tsv)
az role assignment create --assignee "$appId" --role Contributor --scope "$rg"
# The Bicep grants the apps' managed identity "Key Vault Secrets User", which needs role-assignment rights:
az role assignment create --assignee "$appId" --role "Role Based Access Control Administrator" --scope "$rg"

# Trust GitHub's OIDC token for the "pilot" environment of this repo
az ad app federated-credential create --id "$appId" --parameters '{
  "name": "github-pilot",
  "issuer": "https://token.actions.githubusercontent.com",
  "subject": "repo:alichaaraoui/costlive:environment:pilot",
  "audiences": ["api://AzureADTokenExchange"]
}'
echo "AZURE_CLIENT_ID=$appId"
```

## 4. GitHub setup

1. **Pull token for the images.** GHCR images of a private repo are private. Create a classic personal access token with only `read:packages` (GitHub → Settings → Developer settings → Tokens (classic)). Container Apps uses it to pull.
2. **Environment.** Repo → Settings → Environments → New environment `pilot` (optionally add yourself as required reviewer so every deploy asks for approval).
3. **Repository secrets** (Settings → Secrets and variables → Actions):

| Secret | Value |
|---|---|
| `AZURE_CLIENT_ID` | `appId` from step 3 |
| `AZURE_TENANT_ID` | `<TENANT_ID>` |
| `AZURE_SUBSCRIPTION_ID` | `<SUBSCRIPTION_ID>` |
| `POSTGRES_ADMIN_PASSWORD` | a new random password, e.g. `openssl rand -base64 30` (8–128 chars, 3 of: upper, lower, digit, symbol) |
| `GHCR_PULL_TOKEN` | the `read:packages` token |

4. **Repository variables** (same page, Variables tab), for sign-in (M11): `AUTH_AUTHORITY` and `AUTH_CLIENT_ID` (required), `AUTH_AUDIENCE`, `AUTH_JWKS_URI`, `AUTH_ISSUER` (optional). See "WorkOS" below.

The workflow checks these first and stops with the list of missing ones.

### WorkOS (sign-in)

1. WorkOS dashboard → create the environment (Staging first, then Production) → **AuthKit** on. Note the **AuthKit domain** (`https://<name>.authkit.app`) and the **Client ID** (`client_…`).
2. **Redirects**: add `https://<web app>/auth/callback` (and `http://localhost:5174/auth/callback` in Staging for local OIDC testing) as a redirect URI; sign-out redirect `https://<web app>/sign-in`. The dashboard is a public client (authorization code + PKCE, no secret).
3. **Access token claims**: the API needs `sub` (always there) and, to link and name users, `email` and `name`. Add them with a JWT template (`{"email": {{user.email}}, "name": "{{user.first_name}} {{user.last_name}}"}`). Without `email` a first sign-in still works but creates a user `<sub>@users.invalid` that invites can't match.
4. Repository variables: `AUTH_AUTHORITY` = the AuthKit domain, `AUTH_CLIENT_ID` = the client id. Leave `AUTH_AUDIENCE` empty unless the tokens carry an `aud` you want enforced. If the access tokens' `iss` is not the AuthKit domain (check one at jwt.io after the first sign-in), set `AUTH_JWKS_URI=https://api.workos.com/sso/jwks/<client id>` and `AUTH_ISSUER=<the iss value>` instead of relying on discovery.
5. First sign-in: the user lands on "Set up your firm" and becomes its owner; invite the rest from Settings → Team. Existing pilot data stays in "Demo Firm"; to give a real account access, invite its email from the Demo Firm owner (dev sign-in in a local copy of the database) or insert an `organization_members` row by hand.


## 5. Deploy

Actions → **Deploy (Azure)** → Run workflow → resource group `costlive-pilot`, "Run EF migrations" on.

What it does: builds and pushes `ghcr.io/alichaaraoui/costlive-api:<sha>` and `costlive-web:<sha>` → runs the migrate job with the new image (from the second deploy on) → applies `infra/main.bicep` with `infra/pilot.bicepparam` (idempotent; creates everything on the first run, which takes ~10 minutes, mostly Postgres) → on the first deploy, migrates now and restarts the API → waits for `https://<web>/api/health/ready`.

The dashboard URL is printed by the smoke test (`https://costlive-web.<random>.<region>.azurecontainerapps.io`). Custom domain: Container Apps → `costlive-web` → Custom domains → add, with a free managed certificate.

Running the Bicep by hand instead (same result, no image build):

```bash
export POSTGRES_ADMIN_PASSWORD='…' GHCR_TOKEN='…' API_IMAGE=ghcr.io/alichaaraoui/costlive-api:<sha> WEB_IMAGE=ghcr.io/alichaaraoui/costlive-web:<sha>
az deployment group create -g costlive-pilot -p infra/pilot.bicepparam
```

### Settings worth knowing (`infra/pilot.bicepparam`)

| Param | Pilot | When to change |
|---|---|---|
| `enableRedis` | `false` | Turn on before `apiMaxReplicas > 1` (spec 08 §7). Without Redis the template forces one API replica. |
| `apiMinReplicas` / `apiMaxReplicas` | 1 / 1 | Min 1 keeps the live connection warm (no cold start for connectors). |
| `postgresSku` | `Standard_B1ms` | `Standard_D2ds_v5` (General Purpose) when the pilot grows past a few firms. |
| `postgresBackupRetentionDays` | 14 | Up to 35. |
| `postgresGeoRedundantBackup` | `false` | Can only be set when the server is created. |
| `keyVaultPurgeProtection` | `false` | `true` for production (irreversible). |
| `connectorLatestVersion` / `connectorDownloadUrl` / `connectorMinSupported` | empty | Set when a connector release is published (§8). |

## 6. Cost estimate (pilot, USD per month, list prices, East US 2, late 2026)

| Item | Sizing | Approx. |
|---|---|---|
| Container Apps: api | 0.5 vCPU / 1 GiB, 1 replica always on | $15–35 (idle replicas bill at a lower rate; monthly free grant applies) |
| Container Apps: web | 0.25 vCPU / 0.5 GiB, 1 replica | $8–20 |
| PostgreSQL Flexible Server | B1ms + 32 GB storage | ~$17 (backup storage up to the provisioned size is free) |
| Log Analytics + App Insights | < 5 GB/month ingestion (free tier), 1 GB/day cap | $0–10 |
| Key Vault | a few thousand operations | < $1 |
| GHCR | private images | free within the GitHub plan's package storage, then about $0.25/GB |
| **Total without Redis** | | **~$40–80** |
| Azure Cache for Redis (optional) | Basic C0 | + ~$16 |

Check with the Azure pricing calculator before committing; set a budget alert: Cost Management → Budgets → $100/month on `costlive-pilot`.

## 7. Backup and restore runbook

**What is backed up.** Postgres Flexible Server takes automated full backups plus WAL continuously; any point in time inside the retention window (14 days) can be restored. Redis holds nothing that needs a backup (backplane messages and leases are ephemeral). The in-memory project state is rebuilt from Postgres on start.

**Point-in-time restore** (bad migration, deleted data):

```bash
src=$(az postgres flexible-server list -g costlive-pilot --query "[0].name" -o tsv)
# 1. Restore to a NEW server (the original stays untouched)
az postgres flexible-server restore -g costlive-pilot --name "${src}-restore1" \
  --source-server "$src" --restore-time "2026-11-20T14:05:00Z"
# 2. Check it
az postgres flexible-server show -g costlive-pilot -n "${src}-restore1" --query state
# 3. Point the app at it: update the Key Vault secret (same connection string, new host)
kv=$(az keyvault list -g costlive-pilot --query [0].name -o tsv)
az keyvault secret set --vault-name "$kv" --name db-connection-string \
  --value "Host=${src}-restore1.postgres.database.azure.com;Port=5432;Database=costlive;Username=costlive_admin;Password=<POSTGRES_ADMIN_PASSWORD>;SSL Mode=Require;Maximum Pool Size=50"
# 4. Restart the API so it re-reads the secret and reloads every project from the restored data
az containerapp revision restart -g costlive-pilot -n costlive-api \
  --revision $(az containerapp show -g costlive-pilot -n costlive-api --query properties.latestRevisionName -o tsv)
```

The restored server needs its own firewall rule: `az postgres flexible-server firewall-rule create -g costlive-pilot -n "${src}-restore1" --rule-name AllowAzureServices --start-ip-address 0.0.0.0 --end-ip-address 0.0.0.0`. Connected Revit connectors notice the older sequence numbers, get `ResyncRequested` and send a full snapshot, so live models catch up on their own. Later, either keep the restored server (and change `postgres` in the Bicep to adopt it) or copy data back with `pg_dump` / `pg_restore`, then delete the extra server.

**Logical backup** (before risky operations, or to keep a copy outside Azure):

```bash
az postgres flexible-server firewall-rule create -g costlive-pilot -n "$src" --rule-name me \
  --start-ip-address $(curl -s ifconfig.me) --end-ip-address $(curl -s ifconfig.me)
pg_dump "host=$src.postgres.database.azure.com dbname=costlive user=costlive_admin sslmode=require" -Fc -f costlive-$(date +%F).dump
az postgres flexible-server firewall-rule delete -g costlive-pilot -n "$src" --rule-name me --yes
```

Restore a dump into an empty database with `pg_restore --no-owner -d "<connection>" costlive-YYYY-MM-DD.dump`.

**Region outage:** only recoverable if `postgresGeoRedundantBackup` was `true` at creation (`az postgres flexible-server geo-restore`). Not enabled for the pilot.

**Test the restore** once before real customers: restore to a new server, point a local API at it (`ConnectionStrings__Db=… docker compose up api` on another port), open the dashboard, then delete the test server.

## 8. Connector releases

1. Bump `ConnectorVersion` in `src/CostLive.Connector.Revit/App.cs`.
2. `tools/package-connector.sh` → `artifacts/CostLive-Connector-<version>.zip` (Revit 2025 + 2026, installer scripts inside).
3. Publish the zip as a GitHub release asset (or any HTTPS location architects can reach; a private repo's release assets need a GitHub login).
4. Set `connectorLatestVersion`, `connectorDownloadUrl` (and `connectorMinSupported` when an old connector must stop being used) in `infra/pilot.bicepparam` and deploy. Connectors show the banner on their next Revit start.

**Code signing (not done yet).** Unsigned DLLs work in Revit, but Revit 2025+ shows a security prompt for unsigned add-ins and SmartScreen warns about unsigned installers. Plan:
- Get a certificate: Azure Trusted Signing (about $10/month, needs a verified organisation) or an OV code-signing certificate on a hardware token / cloud HSM.
- Sign `CostLive.Connector.Revit.dll` (and `CostLive.Connector.Core.dll`, `CostLive.Contracts.dll`) with `signtool sign /fd SHA256 /tr <timestamp url> /td SHA256` (or the Trusted Signing GitHub Action) on a Windows runner before zipping; sign the PowerShell scripts with `Set-AuthenticodeSignature` so they run under `AllSigned` policies.
- Then an MSI: WiX v5, `Scope="perUser"`, same layout as `Install-CostLive.ps1`, signed; WiX needs a Windows build machine (a `windows-latest` job).
- Later, Autodesk App Store listing (backlog 12) requires signing as well.

## 9. Day-2 operations

- Logs: Container Apps → `costlive-api` → Log stream, or Log Analytics `ContainerAppConsoleLogs_CL` (JSON fields are parsed).
- Traces: Application Insights → Transaction search / Application map (hub methods and SQL appear as spans).
- Roll back: Container Apps → Revisions is single-revision; re-run Deploy on an older commit, or `az containerapp update -g costlive-pilot -n costlive-api --image ghcr.io/alichaaraoui/costlive-api:<older sha>`. Migrations are forward-only; restore the database (§7) if a migration must be undone.
- Tear down everything: `az group delete -n costlive-pilot` (Key Vault stays soft-deleted for 30 days; `az keyvault purge` if you need the name back).
