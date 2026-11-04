// CostLive on AWS (spec 08 §10, docs/deploy-aws.md).
//
// Topology: an internet-facing Application Load Balancer is the only public endpoint. It terminates TLS and routes
// /api/* and /hubs/* straight to the api tasks and everything else to the web tasks (nginx serving the dashboard),
// so the API sees exactly one proxy hop (ForwardedHeaders__ForwardLimit=1). Both services run on ECS Fargate (ARM64)
// in public subnets with public IPs and no NAT gateway; their security groups accept traffic from the ALB only.
// RDS PostgreSQL 17 and the optional ElastiCache Redis sit in isolated subnets reachable from the api tasks only.
import * as cdk from 'aws-cdk-lib';
import * as acm from 'aws-cdk-lib/aws-certificatemanager';
import * as ec2 from 'aws-cdk-lib/aws-ec2';
import * as ecr from 'aws-cdk-lib/aws-ecr';
import * as ecs from 'aws-cdk-lib/aws-ecs';
import * as elasticache from 'aws-cdk-lib/aws-elasticache';
import * as elbv2 from 'aws-cdk-lib/aws-elasticloadbalancingv2';
import * as logs from 'aws-cdk-lib/aws-logs';
import * as rds from 'aws-cdk-lib/aws-rds';
import * as route53 from 'aws-cdk-lib/aws-route53';
import * as route53Targets from 'aws-cdk-lib/aws-route53-targets';
import * as secretsmanager from 'aws-cdk-lib/aws-secretsmanager';
import type { Construct } from 'constructs';
import { authOrigin, type CostLiveConfig } from './config.js';

export interface CostLiveStackProps extends cdk.StackProps {
  config: CostLiveConfig;
}

const API_PORT = 8080;
const WEB_PORT = 80;
const DB_ADMIN = 'costlive_admin';
const DB_NAME = 'costlive';

export class CostLiveStack extends cdk.Stack {
  constructor(scope: Construct, id: string, props: CostLiveStackProps) {
    super(scope, id, props);
    const c = props.config;
    const name = `${c.namePrefix}-${c.environmentName}`;
    const https = c.domainName !== '';
    const apiDesiredCount = c.firstDeploy ? 0 : c.enableRedis ? c.apiDesiredCount : 1; // spec 08 §7: one API task without Redis
    const webDesiredCount = c.firstDeploy ? 0 : 1;

    if (!c.firstDeploy && (c.apiImageTag === 'bootstrap' || c.webImageTag === 'bootstrap')) {
      cdk.Annotations.of(this).addWarningV2(
        'costlive:placeholder-image',
        'apiImageTag/webImageTag are the "bootstrap" placeholder: fine for synth, but a deploy must pass -c apiImageTag=<sha> -c webImageTag=<sha> (deploy.yml does).',
      );
    }

    cdk.Tags.of(this).add('app', 'costlive');
    cdk.Tags.of(this).add('environment', c.environmentName);

    // ------------------------------------------------------------ network
    // No NAT gateway (~$33/month + data): tasks sit in public subnets with a public IP so they can pull from ECR and
    // reach Secrets Manager, CloudWatch Logs and the OIDC issuer; inbound is closed by their security groups.
    const vpc = new ec2.Vpc(this, 'Vpc', {
      ipAddresses: ec2.IpAddresses.cidr('10.40.0.0/16'),
      maxAzs: 2,
      natGateways: 0,
      subnetConfiguration: [
        { name: 'public', subnetType: ec2.SubnetType.PUBLIC, cidrMask: 24 },
        { name: 'data', subnetType: ec2.SubnetType.PRIVATE_ISOLATED, cidrMask: 24 },
      ],
    });

    const albSg = new ec2.SecurityGroup(this, 'AlbSecurityGroup', { vpc, description: 'CostLive ALB', allowAllOutbound: false });
    const apiSg = new ec2.SecurityGroup(this, 'ApiSecurityGroup', { vpc, description: 'CostLive api tasks and the migrate task', allowAllOutbound: true });
    const webSg = new ec2.SecurityGroup(this, 'WebSecurityGroup', { vpc, description: 'CostLive web tasks', allowAllOutbound: true });
    const dbSg = new ec2.SecurityGroup(this, 'DatabaseSecurityGroup', { vpc, description: 'CostLive Postgres', allowAllOutbound: false });
    dbSg.addIngressRule(apiSg, ec2.Port.tcp(5432), 'api and migrate tasks');

    // ------------------------------------------------------------ registries + logs
    const repository = (id: string, repositoryName: string) =>
      new ecr.Repository(this, id, {
        repositoryName,
        imageScanOnPush: true,
        imageTagMutability: ecr.TagMutability.IMMUTABLE, // tags are commit shas
        lifecycleRules: [{ description: 'keep the last 30 images', maxImageCount: 30 }],
        // Images can be rebuilt from any commit; a failed first deploy must not leave a repository whose name blocks
        // the next one. Deleting the stack needs the repositories emptied first (docs/deploy-aws.md §12).
        removalPolicy: cdk.RemovalPolicy.DESTROY,
      });
    const apiRepo = repository('ApiRepository', `${c.namePrefix}-api`);
    const webRepo = repository('WebRepository', `${c.namePrefix}-web`);

    const retention = toRetention(c.logRetentionDays);
    const logGroup = (id: string, suffix: string) =>
      new logs.LogGroup(this, id, { logGroupName: `/${c.namePrefix}/${c.environmentName}/${suffix}`, retention, removalPolicy: cdk.RemovalPolicy.DESTROY });
    const apiLogs = logGroup('ApiLogs', 'api');
    const webLogs = logGroup('WebLogs', 'web');
    const migrateLogs = logGroup('MigrateLogs', 'migrate');

    // ------------------------------------------------------------ database
    const db = new rds.DatabaseInstance(this, 'Database', {
      engine: rds.DatabaseInstanceEngine.postgres({ version: rds.PostgresEngineVersion.VER_17 }),
      instanceType: new ec2.InstanceType(c.dbInstanceType),
      vpc,
      vpcSubnets: { subnetType: ec2.SubnetType.PRIVATE_ISOLATED },
      securityGroups: [dbSg],
      publiclyAccessible: false,
      multiAz: false,
      databaseName: DB_NAME,
      // Secrets Manager secret {username, password, host, port, dbname, ...}; the API gets only the password.
      // Generated secret name: a fixed one would collide with its own pending deletion after a failed first deploy.
      credentials: rds.Credentials.fromGeneratedSecret(DB_ADMIN),
      storageType: rds.StorageType.GP3,
      allocatedStorage: c.dbAllocatedStorageGb,
      maxAllocatedStorage: c.dbMaxAllocatedStorageGb,
      storageEncrypted: true,
      // Automated backups + transaction logs: point-in-time restore to any second inside the window (docs/deploy-aws.md §10).
      backupRetention: cdk.Duration.days(c.dbBackupRetentionDays),
      preferredBackupWindow: '07:00-07:30', // UTC, before the US workday
      preferredMaintenanceWindow: 'sun:08:00-sun:08:30',
      deleteAutomatedBackups: false,
      copyTagsToSnapshot: true,
      autoMinorVersionUpgrade: true,
      deletionProtection: true,
      removalPolicy: cdk.RemovalPolicy.SNAPSHOT,
      // rds.force_ssl defaults to 1 on PostgreSQL 15+, so TLS is required (the connection string asks for it too).
    });
    const dbSecret = db.secret!;

    // Npgsql reads the password from PGPASSWORD when the connection string has none, so the string itself holds no
    // secret and the password reaches the container straight from Secrets Manager.
    // dbHostOverride: after a point-in-time restore to a new instance (docs/deploy-aws.md §10).
    const dbHost = c.dbHostOverride !== '' ? c.dbHostOverride : db.dbInstanceEndpointAddress;
    const dbConnectionString =
      `Host=${dbHost};Port=${db.dbInstanceEndpointPort};Database=${DB_NAME};` +
      `Username=${DB_ADMIN};SSL Mode=Require;Maximum Pool Size=50`;
    const dbSecrets = { PGPASSWORD: ecs.Secret.fromSecretsManager(dbSecret, 'password') };

    // ------------------------------------------------------------ redis (optional)
    let redisEnv: Record<string, string> = {};
    let redisSecrets: Record<string, ecs.Secret> = {};
    let redisEndpoint: string | undefined;
    if (c.enableRedis) {
      const redisSg = new ec2.SecurityGroup(this, 'RedisSecurityGroup', { vpc, description: 'CostLive Redis', allowAllOutbound: false });
      redisSg.addIngressRule(apiSg, ec2.Port.tcp(6379), 'api tasks');
      const subnets = new elasticache.CfnSubnetGroup(this, 'RedisSubnets', {
        description: 'CostLive Redis',
        subnetIds: vpc.isolatedSubnets.map((s) => s.subnetId),
      });
      const authToken = new secretsmanager.Secret(this, 'RedisAuthToken', {
        description: 'ElastiCache AUTH token for the CostLive SignalR backplane',
        generateSecretString: { passwordLength: 64, excludePunctuation: true },
      });
      const redis = new elasticache.CfnReplicationGroup(this, 'Redis', {
        replicationGroupDescription: 'CostLive SignalR backplane and project leases',
        engine: 'redis',
        engineVersion: '7.1',
        cacheNodeType: 'cache.t4g.micro',
        numCacheClusters: 1,
        automaticFailoverEnabled: false,
        port: 6379,
        transitEncryptionEnabled: true,
        atRestEncryptionEnabled: true,
        authToken: authToken.secretValue.unsafeUnwrap(), // CloudFormation dynamic reference, not the value
        cacheSubnetGroupName: subnets.ref,
        securityGroupIds: [redisSg.securityGroupId],
      });
      redisEndpoint = `${redis.attrPrimaryEndPointAddress}:${redis.attrPrimaryEndPointPort}`;
      redisEnv = { REDIS_ENDPOINT: redisEndpoint, Redis__KeyPrefix: name };
      redisSecrets = { REDIS_AUTH_TOKEN: ecs.Secret.fromSecretsManager(authToken) };
    }

    // ------------------------------------------------------------ load balancer
    const alb = new elbv2.ApplicationLoadBalancer(this, 'Alb', {
      vpc,
      vpcSubnets: { subnetType: ec2.SubnetType.PUBLIC },
      internetFacing: true,
      securityGroup: albSg,
      loadBalancerName: name,
      idleTimeout: cdk.Duration.seconds(c.albIdleTimeoutSeconds), // SignalR WebSockets stay open through it
      http2Enabled: true,
      dropInvalidHeaderFields: true,
    });

    let zone: route53.IHostedZone | undefined;
    if (c.hostedZoneId !== '') {
      zone = route53.HostedZone.fromHostedZoneAttributes(this, 'Zone', { hostedZoneId: c.hostedZoneId, zoneName: c.hostedZoneName });
    }
    const publicUrl = https ? `https://${c.domainName}` : `http://${alb.loadBalancerDnsName}`;

    // ------------------------------------------------------------ ecs
    const cluster = new ecs.Cluster(this, 'Cluster', {
      vpc,
      clusterName: name,
      containerInsightsV2: ecs.ContainerInsights.DISABLED, // pilot: CloudWatch Logs + ALB metrics are enough
    });
    const runtimePlatform: ecs.RuntimePlatform = {
      cpuArchitecture: ecs.CpuArchitecture.ARM64,
      operatingSystemFamily: ecs.OperatingSystemFamily.LINUX,
    };
    const apiImage = ecs.ContainerImage.fromEcrRepository(apiRepo, c.apiImageTag);
    const webImage = ecs.ContainerImage.fromEcrRepository(webRepo, c.webImageTag);

    const apiEnv: Record<string, string> = {
      ASPNETCORE_ENVIRONMENT: 'Production',
      ASPNETCORE_URLS: `http://+:${API_PORT}`,
      ConnectionStrings__Db: dbConnectionString,
      // client → ALB (appends the client address to X-Forwarded-For, sets X-Forwarded-Proto) → api: one hop.
      ForwardedHeaders__Enabled: 'true',
      ForwardedHeaders__ForwardLimit: '1',
      Cors__Origins__0: publicUrl,
      App__PublicUrl: publicUrl,
      Telemetry__ServiceName: 'costlive-api',
      Shutdown__TimeoutSeconds: '25',
      Auth__Mode: 'Oidc',
      Auth__Authority: c.authAuthority,
      Auth__ClientId: c.authClientId,
      ...optional({
        Auth__Audience: c.authAudience,
        Auth__JwksUri: c.authJwksUri,
        Auth__Issuer: c.authIssuer,
        Telemetry__OtlpEndpoint: c.otlpEndpoint,
        Telemetry__OtlpProtocol: c.otlpProtocol,
        Connector__LatestVersion: c.connectorLatestVersion,
        Connector__DownloadUrl: c.connectorDownloadUrl,
        Connector__MinSupported: c.connectorMinSupported,
      }),
      ...redisEnv,
    };

    const apiTask = new ecs.FargateTaskDefinition(this, 'ApiTask', { family: `${name}-api`, cpu: 512, memoryLimitMiB: 1024, runtimePlatform });
    apiTask.addContainer('api', {
      image: apiImage,
      essential: true,
      environment: apiEnv,
      secrets: { ...dbSecrets, ...redisSecrets },
      // With Redis the connection string carries the AUTH token, which only exists inside the task: assemble it there.
      // exec keeps dotnet as PID 1 so it receives SIGTERM for the graceful shutdown (spec 08 §9).
      ...(c.enableRedis
        ? {
            entryPoint: ['/bin/sh', '-c'],
            command: [
              'export Redis__ConnectionString="$REDIS_ENDPOINT,password=$REDIS_AUTH_TOKEN,ssl=True,abortConnect=False"; exec dotnet CostLive.Api.dll',
            ],
          }
        : {}),
      portMappings: [{ containerPort: API_PORT, name: 'http' }],
      stopTimeout: cdk.Duration.seconds(30), // Shutdown__TimeoutSeconds (25) + margin
      logging: ecs.LogDrivers.awsLogs({ logGroup: apiLogs, streamPrefix: 'api' }),
    });

    const webTask = new ecs.FargateTaskDefinition(this, 'WebTask', { family: `${name}-web`, cpu: 256, memoryLimitMiB: 512, runtimePlatform });
    webTask.addContainer('web', {
      image: webImage,
      essential: true,
      environment: {
        // The ALB sends /api and /hubs to the api target group, so nginx's own proxy locations are never reached on
        // AWS. nginx still needs a resolvable upstream to start; this address is deliberately a dead end.
        API_UPSTREAM: 'http://127.0.0.1:9',
        // CSP connect-src for the OIDC issuer (the dashboard fetches its discovery, JWKS and token endpoint).
        AUTH_ORIGIN: authOrigin(c.authAuthority),
      },
      portMappings: [{ containerPort: WEB_PORT, name: 'http' }],
      logging: ecs.LogDrivers.awsLogs({ logGroup: webLogs, streamPrefix: 'web' }),
    });

    // Release step (deploy.yml): `dotnet CostLive.Api.dll --migrate` from the API image as a one-off task, before the
    // api service moves to the new image. Same network and security group as the api tasks.
    const migrateTask = new ecs.FargateTaskDefinition(this, 'MigrateTask', { family: `${name}-migrate`, cpu: 512, memoryLimitMiB: 1024, runtimePlatform });
    migrateTask.addContainer('migrate', {
      image: apiImage,
      essential: true,
      command: ['--migrate'],
      environment: { ConnectionStrings__Db: dbConnectionString },
      secrets: dbSecrets,
      logging: ecs.LogDrivers.awsLogs({ logGroup: migrateLogs, streamPrefix: 'migrate' }),
    });

    const serviceDefaults = {
      cluster,
      assignPublicIp: true,
      vpcSubnets: { subnetType: ec2.SubnetType.PUBLIC },
      minHealthyPercent: 100, // the new task is healthy before the old one stops (spec 08 §7: the lease covers the overlap)
      maxHealthyPercent: 200,
      circuitBreaker: { enable: true, rollback: true },
      propagateTags: ecs.PropagatedTagSource.SERVICE,
    };
    const apiService = new ecs.FargateService(this, 'ApiService', {
      ...serviceDefaults,
      serviceName: `${name}-api`,
      taskDefinition: apiTask,
      desiredCount: apiDesiredCount,
      securityGroups: [apiSg],
      healthCheckGracePeriod: cdk.Duration.seconds(120),
    });
    const webService = new ecs.FargateService(this, 'WebService', {
      ...serviceDefaults,
      serviceName: `${name}-web`,
      taskDefinition: webTask,
      desiredCount: webDesiredCount,
      securityGroups: [webSg],
      healthCheckGracePeriod: cdk.Duration.seconds(30),
    });

    const apiTargets = new elbv2.ApplicationTargetGroup(this, 'ApiTargets', {
      vpc,
      targetType: elbv2.TargetType.IP,
      protocol: elbv2.ApplicationProtocol.HTTP,
      port: API_PORT,
      targets: [apiService],
      deregistrationDelay: cdk.Duration.seconds(30),
      // SignalR negotiate and the following connect must reach the same task once there is more than one.
      stickinessCookieDuration: cdk.Duration.hours(8),
      healthCheck: {
        path: '/api/health/ready', // db (+ redis) reachable and not shutting down (spec 08 §9)
        healthyHttpCodes: '200',
        interval: cdk.Duration.seconds(15),
        timeout: cdk.Duration.seconds(5),
        healthyThresholdCount: 2,
        unhealthyThresholdCount: 3,
      },
    });
    const webTargets = new elbv2.ApplicationTargetGroup(this, 'WebTargets', {
      vpc,
      targetType: elbv2.TargetType.IP,
      protocol: elbv2.ApplicationProtocol.HTTP,
      port: WEB_PORT,
      targets: [webService],
      deregistrationDelay: cdk.Duration.seconds(15),
      healthCheck: {
        path: '/',
        healthyHttpCodes: '200',
        interval: cdk.Duration.seconds(30),
        timeout: cdk.Duration.seconds(5),
        healthyThresholdCount: 2,
        unhealthyThresholdCount: 3,
      },
    });

    let listener: elbv2.ApplicationListener;
    if (https) {
      const certificate = c.certificateArn !== ''
        ? acm.Certificate.fromCertificateArn(this, 'Certificate', c.certificateArn)
        : new acm.Certificate(this, 'Certificate', {
            domainName: c.domainName,
            // With a hosted zone the validation record is created for you; without one CloudFormation waits until
            // you add the CNAME it shows in the stack events / ACM console (docs/deploy-aws.md §7).
            validation: zone ? acm.CertificateValidation.fromDns(zone) : acm.CertificateValidation.fromDns(),
          });
      listener = alb.addListener('Https', {
        port: 443,
        protocol: elbv2.ApplicationProtocol.HTTPS,
        certificates: [certificate],
        sslPolicy: elbv2.SslPolicy.RECOMMENDED_TLS,
        defaultTargetGroups: [webTargets],
        open: true,
      });
      alb.addRedirect({ sourcePort: 80, sourceProtocol: elbv2.ApplicationProtocol.HTTP, targetPort: 443, targetProtocol: elbv2.ApplicationProtocol.HTTPS });
      if (zone) {
        new route53.ARecord(this, 'AliasRecord', {
          zone,
          recordName: c.domainName,
          target: route53.RecordTarget.fromAlias(new route53Targets.LoadBalancerTarget(alb)),
        });
      }
    } else {
      // HTTP-only: for a smoke test before a domain exists. OIDC sign-in needs HTTPS (PKCE uses Web Crypto, which
      // browsers only expose on secure origins), so real use needs domainName.
      listener = alb.addListener('Http', {
        port: 80,
        protocol: elbv2.ApplicationProtocol.HTTP,
        defaultTargetGroups: [webTargets],
        open: true,
      });
    }
    listener.addTargetGroups('ApiRoutes', {
      priority: 10,
      conditions: [elbv2.ListenerCondition.pathPatterns(['/api/*', '/hubs/*'])],
      targetGroups: [apiTargets],
    });

    // ------------------------------------------------------------ outputs (deploy.yml reads these)
    const out = (id: string, value: string, description: string) => new cdk.CfnOutput(this, id, { value, description });
    out('PublicUrl', publicUrl, 'Dashboard URL (also the connector serverUrl)');
    out('LoadBalancerDnsName', alb.loadBalancerDnsName, 'Point the domain here (CNAME or alias) when Route 53 is not used');
    out('ClusterName', cluster.clusterName, 'ECS cluster');
    out('ApiServiceName', apiService.serviceName, 'ECS api service');
    out('WebServiceName', webService.serviceName, 'ECS web service');
    out('MigrateTaskFamily', `${name}-migrate`, 'Task definition family of the one-off migrate task');
    out('MigrateTaskDefinitionArn', migrateTask.taskDefinitionArn, 'Migrate task definition (image of the last cdk deploy)');
    out('TaskSubnets', vpc.publicSubnets.map((s) => s.subnetId).join(','), 'Subnets for the migrate task (public IP on)');
    out('ApiSecurityGroupId', apiSg.securityGroupId, 'Security group for the migrate task');
    out('ApiRepositoryUri', apiRepo.repositoryUri, 'ECR repository for the API image');
    out('WebRepositoryUri', webRepo.repositoryUri, 'ECR repository for the web image');
    out('DatabaseInstanceId', db.instanceIdentifier, 'RDS instance (point-in-time restore source)');
    out('DatabaseEndpoint', db.dbInstanceEndpointAddress, 'RDS endpoint (private)');
    out('DatabaseSecretArn', dbSecret.secretArn, 'Secrets Manager secret with the admin credentials');
    out('ApiLogGroup', apiLogs.logGroupName, 'CloudWatch log group of the API');
    out('MigrateLogGroup', migrateLogs.logGroupName, 'CloudWatch log group of the migrate task');
    if (redisEndpoint) out('RedisEndpoint', redisEndpoint, 'ElastiCache primary endpoint (TLS)');
  }
}

/** Only the non-empty values: empty optional settings are left unset rather than set to "". */
function optional(values: Record<string, string>): Record<string, string> {
  return Object.fromEntries(Object.entries(values).filter(([, v]) => v !== ''));
}

function toRetention(days: number): logs.RetentionDays {
  const allowed = Object.values(logs.RetentionDays).filter((v): v is number => typeof v === 'number');
  if (!allowed.includes(days)) throw new Error(`logRetentionDays must be one of ${allowed.join(', ')}`);
  return days as logs.RetentionDays;
}
