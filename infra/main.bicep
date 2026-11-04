// CostLive on Azure (spec 08 §10, docs/deploy-azure.md).
// Resource-group scope:
//   az deployment group create -g <rg> -f infra/main.bicep -p infra/pilot.bicepparam -p postgresAdminPassword=... ghcrToken=...
//
// Topology: web (nginx + dashboard, the only public endpoint) proxies /api and /hubs to the api app over the
// environment's internal network; the api has internal ingress only. Postgres Flexible Server with automated
// backups and point-in-time restore; Azure Cache for Redis only when enableRedis (needed for > 1 api replica).
// Secrets live in Key Vault and are read by a user-assigned managed identity.

targetScope = 'resourceGroup'

@description('Azure region for every resource.')
param location string = resourceGroup().location

@description('Short lowercase prefix for resource names, e.g. costlive.')
@minLength(3)
@maxLength(12)
param namePrefix string = 'costlive'

@description('Environment label used in tags and ASPNETCORE_ENVIRONMENT-independent names, e.g. pilot.')
param environmentName string = 'pilot'

@description('API image, e.g. ghcr.io/alichaaraoui/costlive-api:<sha>. The first deploy may use a placeholder; deploy.yml sets real tags.')
param apiImage string

@description('Web image, e.g. ghcr.io/alichaaraoui/costlive-web:<sha>.')
param webImage string

@description('GHCR user that owns the read:packages token.')
param ghcrUsername string

@description('GitHub token with read:packages, so Container Apps can pull private GHCR images. Stored in Key Vault.')
@secure()
param ghcrToken string

@description('Postgres administrator login.')
param postgresAdminLogin string = 'costlive_admin'

@description('Postgres administrator password. Stored in Key Vault inside the connection string.')
@secure()
param postgresAdminPassword string

@description('Postgres compute SKU. Burstable B1ms is enough for a pilot.')
param postgresSku string = 'Standard_B1ms'

@description('Postgres storage in GiB.')
param postgresStorageGb int = 32

@description('Automated backup retention, 7 to 35 days; point-in-time restore works anywhere inside it.')
@minValue(7)
@maxValue(35)
param postgresBackupRetentionDays int = 14

@description('Geo-redundant backups (restore into the paired region). Only settable at server creation.')
param postgresGeoRedundantBackup bool = false

@description('Azure Cache for Redis for the SignalR backplane and project leases. Required before apiMaxReplicas > 1.')
param enableRedis bool = false

@description('API replicas. Keep 1/1 without Redis (spec 08 §7).')
@minValue(1)
param apiMinReplicas int = 1

@minValue(1)
param apiMaxReplicas int = 1

@description('Key Vault purge protection (irreversible). Recommended for production.')
param keyVaultPurgeProtection bool = false

@description('Connector update channel served by GET /api/connector/latest. Empty = no update notice.')
param connectorLatestVersion string = ''
param connectorDownloadUrl string = ''
param connectorMinSupported string = ''

@description('M11 sign-in (spec 04 §6): OIDC issuer, e.g. the WorkOS AuthKit domain https://<name>.authkit.app. Required: the API refuses to start without it.')
param authAuthority string = ''
@description('OIDC client id the dashboard uses (WorkOS: client_…).')
param authClientId string = ''
@description('Expected access-token audience; empty = not validated.')
param authAudience string = ''
@description('Alternative to discovery: JWKS URL (e.g. https://api.workos.com/sso/jwks/<client id>) with authIssuer.')
param authJwksUri string = ''
param authIssuer string = ''

var tags = {
  app: 'costlive'
  environment: environmentName
}
var suffix = uniqueString(resourceGroup().id, namePrefix)
var apiAppName = '${namePrefix}-api'
var webAppName = '${namePrefix}-web'
var migrateJobName = '${namePrefix}-migrate'
var maxReplicas = enableRedis ? max(apiMinReplicas, apiMaxReplicas) : 1

// ---------------------------------------------------------------- observability

resource logs 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: '${namePrefix}-logs-${suffix}'
  location: location
  tags: tags
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 30
    workspaceCapping: { dailyQuotaGb: 1 } // pilot guard rail against runaway ingestion cost
  }
}

resource insights 'Microsoft.Insights/components@2020-02-02' = {
  name: '${namePrefix}-insights-${suffix}'
  location: location
  tags: tags
  kind: 'web'
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: logs.id
  }
}

// ---------------------------------------------------------------- identity + secrets

resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: '${namePrefix}-id-${suffix}'
  location: location
  tags: tags
}

resource vault 'Microsoft.KeyVault/vaults@2023-07-01' = {
  name: take('${namePrefix}kv${suffix}', 24)
  location: location
  tags: tags
  properties: {
    tenantId: subscription().tenantId
    sku: { family: 'A', name: 'standard' }
    enableRbacAuthorization: true
    enableSoftDelete: true
    softDeleteRetentionInDays: 30
    // Purge protection can never be turned off again, and it blocks re-creating a deleted vault of the same name
    // for the retention period. Off for the pilot (easy teardown); turn on for production.
    enablePurgeProtection: keyVaultPurgeProtection ? true : null
  }
}

// Key Vault Secrets User for the apps' identity.
resource vaultSecretsUser 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(vault.id, identity.id, '4633458b-17de-408a-b874-0445c86b69e6')
  scope: vault
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '4633458b-17de-408a-b874-0445c86b69e6')
    principalId: identity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

resource postgres 'Microsoft.DBforPostgreSQL/flexibleServers@2024-08-01' = {
  name: '${namePrefix}-pg-${suffix}'
  location: location
  tags: tags
  sku: {
    name: postgresSku
    tier: startsWith(postgresSku, 'Standard_B') ? 'Burstable' : 'GeneralPurpose'
  }
  properties: {
    version: '17'
    administratorLogin: postgresAdminLogin
    administratorLoginPassword: postgresAdminPassword
    storage: {
      storageSizeGB: postgresStorageGb
      autoGrow: 'Enabled'
    }
    backup: {
      backupRetentionDays: postgresBackupRetentionDays
      geoRedundantBackup: postgresGeoRedundantBackup ? 'Enabled' : 'Disabled'
    }
    highAvailability: { mode: 'Disabled' }
    network: { publicNetworkAccess: 'Enabled' }
    authConfig: {
      activeDirectoryAuth: 'Disabled'
      passwordAuth: 'Enabled'
    }
  }

  resource database 'databases' = {
    name: 'costlive'
    properties: {
      charset: 'UTF8'
      collation: 'en_US.utf8'
    }
  }

  // 0.0.0.0 = "allow Azure services": Container Apps egress IPs aren't fixed on the consumption plan.
  // TLS is required (server default). Move to VNet integration + private access before production data.
  resource allowAzure 'firewallRules' = {
    name: 'AllowAzureServices'
    properties: {
      startIpAddress: '0.0.0.0'
      endIpAddress: '0.0.0.0'
    }
  }
}

resource redis 'Microsoft.Cache/redis@2024-03-01' = if (enableRedis) {
  name: '${namePrefix}-redis-${suffix}'
  location: location
  tags: tags
  properties: {
    sku: { name: 'Basic', family: 'C', capacity: 0 }
    enableNonSslPort: false
    minimumTlsVersion: '1.2'
    publicNetworkAccess: 'Enabled'
    redisVersion: '6'
  }
}

var dbConnectionString = 'Host=${postgres.properties.fullyQualifiedDomainName};Port=5432;Database=costlive;Username=${postgresAdminLogin};Password=${postgresAdminPassword};SSL Mode=Require;Maximum Pool Size=50'

resource dbSecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: vault
  name: 'db-connection-string'
  properties: { value: dbConnectionString }
}

resource ghcrSecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: vault
  name: 'ghcr-token'
  properties: { value: ghcrToken }
}

resource redisSecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = if (enableRedis) {
  parent: vault
  name: 'redis-connection-string'
  properties: {
    value: '${redis!.properties.hostName}:${redis!.properties.sslPort},password=${redis!.listKeys().primaryKey},ssl=True,abortConnect=False'
  }
}

// ---------------------------------------------------------------- container apps

resource environment 'Microsoft.App/managedEnvironments@2024-10-02-preview' = {
  name: '${namePrefix}-env-${suffix}'
  location: location
  tags: tags
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logs.properties.customerId
        sharedKey: logs.listKeys().primarySharedKey
      }
    }
    // Managed OpenTelemetry agent: the platform injects OTEL_EXPORTER_OTLP_ENDPOINT into every app, and the API
    // exports to it (spec 08 §8). Traces and logs go to Application Insights; it doesn't accept OTLP metrics, so
    // custom metrics are read from the API's traces/logs or added later via an otlp destination.
    appInsightsConfiguration: {
      connectionString: insights.properties.ConnectionString
    }
    openTelemetryConfiguration: {
      tracesConfiguration: { destinations: [ 'appInsights' ] }
      logsConfiguration: { destinations: [ 'appInsights' ] }
    }
    workloadProfiles: [
      { name: 'Consumption', workloadProfileType: 'Consumption' }
    ]
  }
}

var registries = [
  {
    server: 'ghcr.io'
    username: ghcrUsername
    passwordSecretRef: 'ghcr-token'
  }
]

var baseSecrets = [
  { name: 'db-connection-string', keyVaultUrl: dbSecret.properties.secretUri, identity: identity.id }
  { name: 'ghcr-token', keyVaultUrl: ghcrSecret.properties.secretUri, identity: identity.id }
]
var apiSecrets = concat(baseSecrets, enableRedis ? [
  { name: 'redis-connection-string', keyVaultUrl: redisSecret!.properties.secretUri, identity: identity.id }
] : [])

var apiEnv = concat([
  { name: 'ASPNETCORE_ENVIRONMENT', value: 'Production' }
  { name: 'ASPNETCORE_URLS', value: 'http://+:8080' }
  { name: 'ConnectionStrings__Db', secretRef: 'db-connection-string' }
  { name: 'ForwardedHeaders__Enabled', value: 'true' }
  { name: 'ForwardedHeaders__ForwardLimit', value: '2' } // ingress → web nginx (overwrites XFF) → ingress → api
  { name: 'Cors__Origins__0', value: 'https://${webAppName}.${environment.properties.defaultDomain}' }
  { name: 'Telemetry__ServiceName', value: 'costlive-api' }
  { name: 'Shutdown__TimeoutSeconds', value: '25' }
  { name: 'Connector__LatestVersion', value: connectorLatestVersion }
  { name: 'Connector__DownloadUrl', value: connectorDownloadUrl }
  { name: 'Connector__MinSupported', value: connectorMinSupported }
  { name: 'Auth__Mode', value: 'Oidc' }
  { name: 'Auth__Authority', value: authAuthority }
  { name: 'Auth__ClientId', value: authClientId }
  { name: 'Auth__Audience', value: authAudience }
  { name: 'Auth__JwksUri', value: authJwksUri }
  { name: 'Auth__Issuer', value: authIssuer }
  { name: 'App__PublicUrl', value: 'https://${webAppName}.${environment.properties.defaultDomain}' }
], enableRedis ? [
  { name: 'Redis__ConnectionString', secretRef: 'redis-connection-string' }
  { name: 'Redis__KeyPrefix', value: '${namePrefix}-${environmentName}' }
] : [])

resource api 'Microsoft.App/containerApps@2024-10-02-preview' = {
  name: apiAppName
  location: location
  tags: tags
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${identity.id}': {} }
  }
  dependsOn: [ vaultSecretsUser ]
  properties: {
    environmentId: environment.id
    workloadProfileName: 'Consumption'
    configuration: {
      activeRevisionsMode: 'Single'
      ingress: {
        external: false // reachable only from the web app inside the environment
        targetPort: 8080
        transport: 'http'
        allowInsecure: true // plain HTTP inside the environment; TLS ends at the web app's public ingress
      }
      registries: registries
      secrets: apiSecrets
    }
    template: {
      terminationGracePeriodSeconds: 30
      containers: [
        {
          name: 'api'
          image: apiImage
          resources: { cpu: json('0.5'), memory: '1Gi' }
          env: apiEnv
          probes: [
            {
              type: 'Startup'
              httpGet: { path: '/api/health/live', port: 8080 }
              periodSeconds: 5
              failureThreshold: 24
            }
            {
              type: 'Liveness'
              httpGet: { path: '/api/health/live', port: 8080 }
              periodSeconds: 15
              failureThreshold: 3
            }
            {
              type: 'Readiness'
              httpGet: { path: '/api/health/ready', port: 8080 }
              periodSeconds: 10
              failureThreshold: 3
            }
          ]
        }
      ]
      scale: {
        minReplicas: apiMinReplicas
        maxReplicas: maxReplicas
        rules: [
          { name: 'http', http: { metadata: { concurrentRequests: '200' } } }
        ]
      }
    }
  }
}

resource web 'Microsoft.App/containerApps@2024-10-02-preview' = {
  name: webAppName
  location: location
  tags: tags
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${identity.id}': {} }
  }
  dependsOn: [ vaultSecretsUser ]
  properties: {
    environmentId: environment.id
    workloadProfileName: 'Consumption'
    configuration: {
      activeRevisionsMode: 'Single'
      ingress: {
        external: true
        targetPort: 80
        transport: 'auto' // WebSockets for /hubs
        allowInsecure: false // HTTP is redirected to HTTPS
      }
      registries: registries
      secrets: [ baseSecrets[1] ]
    }
    template: {
      containers: [
        {
          name: 'web'
          image: webImage
          resources: { cpu: json('0.25'), memory: '0.5Gi' }
          env: [
            { name: 'API_UPSTREAM', value: 'http://${apiAppName}' }
            // CSP connect-src for the OIDC issuer (the dashboard fetches its discovery, JWKS and token endpoint).
            { name: 'AUTH_ORIGIN', value: empty(authAuthority) ? '' : 'https://${split(split(authAuthority, '://')[1], '/')[0]}' }
          ]
          probes: [
            {
              type: 'Liveness'
              httpGet: { path: '/', port: 80 }
              periodSeconds: 30
            }
          ]
        }
      ]
      scale: { minReplicas: 1, maxReplicas: 2 }
    }
  }
}

// Release step: `dotnet CostLive.Api.dll --migrate` from the API image, started by deploy.yml before the API update.
resource migrate 'Microsoft.App/jobs@2024-10-02-preview' = {
  name: migrateJobName
  location: location
  tags: tags
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${identity.id}': {} }
  }
  dependsOn: [ vaultSecretsUser ]
  properties: {
    environmentId: environment.id
    workloadProfileName: 'Consumption'
    configuration: {
      triggerType: 'Manual'
      replicaTimeout: 600
      replicaRetryLimit: 0
      manualTriggerConfig: { parallelism: 1, replicaCompletionCount: 1 }
      registries: registries
      secrets: baseSecrets
    }
    template: {
      containers: [
        {
          name: 'migrate'
          image: apiImage
          args: [ '--migrate' ]
          resources: { cpu: json('0.5'), memory: '1Gi' }
          env: [
            { name: 'ConnectionStrings__Db', secretRef: 'db-connection-string' }
          ]
        }
      ]
    }
  }
}

output webUrl string = 'https://${web.properties.configuration.ingress.fqdn}'
output apiAppName string = api.name
output webAppName string = web.name
output migrateJobName string = migrate.name
output postgresServer string = postgres.name
output postgresFqdn string = postgres.properties.fullyQualifiedDomainName
output keyVaultName string = vault.name
output appInsightsName string = insights.name
output redisEnabled bool = enableRedis
