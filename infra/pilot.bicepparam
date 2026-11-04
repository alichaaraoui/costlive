// Pilot settings (docs/deploy-azure.md). No secrets in this file: they come from environment variables, which
// deploy.yml sets from repository secrets (or export them yourself before `az deployment group create`).
using 'main.bicep'

param namePrefix = 'costlive'
param environmentName = 'pilot'

// deploy.yml sets API_IMAGE / WEB_IMAGE to the ghcr.io/<owner>/costlive-{api,web}:<commit sha> images it just pushed.
param apiImage = readEnvironmentVariable('API_IMAGE', 'ghcr.io/alichaaraoui/costlive-api:latest')
param webImage = readEnvironmentVariable('WEB_IMAGE', 'ghcr.io/alichaaraoui/costlive-web:latest')

param ghcrUsername = readEnvironmentVariable('GHCR_USERNAME', 'alichaaraoui')
param ghcrToken = readEnvironmentVariable('GHCR_TOKEN', '')
param postgresAdminPassword = readEnvironmentVariable('POSTGRES_ADMIN_PASSWORD', '')

// M11 sign-in (spec 04 §6.6): WorkOS AuthKit. Not secrets (public client + issuer), but kept out of git per environment.
param authAuthority = readEnvironmentVariable('AUTH_AUTHORITY', '')
param authClientId = readEnvironmentVariable('AUTH_CLIENT_ID', '')
param authAudience = readEnvironmentVariable('AUTH_AUDIENCE', '')
param authJwksUri = readEnvironmentVariable('AUTH_JWKS_URI', '')
param authIssuer = readEnvironmentVariable('AUTH_ISSUER', '')

param postgresSku = 'Standard_B1ms'
param postgresStorageGb = 32
param postgresBackupRetentionDays = 14
param postgresGeoRedundantBackup = false

// One API replica until Redis is on (spec 08 §7).
param enableRedis = false
param apiMinReplicas = 1
param apiMaxReplicas = 1
