import * as cdk from 'aws-cdk-lib';
import { Match, Template } from 'aws-cdk-lib/assertions';
import { describe, expect, it } from 'vitest';
import { authOrigin, defaultConfig, validate, type CostLiveConfig } from '../lib/config.js';
import { CostLiveStack } from '../lib/costlive-stack.js';

function synth(overrides: Partial<CostLiveConfig> = {}): Template {
  const app = new cdk.App();
  const stack = new CostLiveStack(app, 'CostLivePilot', {
    config: validate({
      ...defaultConfig,
      authAuthority: 'https://example-tenant.authkit.app',
      authClientId: 'client_test',
      apiImageTag: 'abc123',
      webImageTag: 'abc123',
      ...overrides,
    }),
  });
  return Template.fromStack(stack);
}

type Resource = { Properties: Record<string, unknown> };

function containerEnv(t: Template, family: string): Record<string, unknown> {
  const defs = Object.values(t.findResources('AWS::ECS::TaskDefinition', { Properties: { Family: family } })) as Resource[];
  expect(defs).toHaveLength(1);
  const container = (defs[0]!.Properties.ContainerDefinitions as Array<{ Environment: Array<{ Name: string; Value: unknown }> }>)[0]!;
  return Object.fromEntries(container.Environment.map((e) => [e.Name, e.Value]));
}

describe('database', () => {
  const t = synth();

  it('is encrypted, private, protected and backed up for 7 days', () => {
    t.hasResourceProperties('AWS::RDS::DBInstance', {
      Engine: 'postgres',
      EngineVersion: Match.stringLikeRegexp('^17'),
      DBInstanceClass: 'db.t4g.micro',
      StorageEncrypted: true,
      PubliclyAccessible: false,
      DeletionProtection: true,
      BackupRetentionPeriod: 7,
    });
    t.hasResource('AWS::RDS::DBInstance', { DeletionPolicy: 'Snapshot', UpdateReplacePolicy: 'Snapshot' });
  });

  it('keeps the password in Secrets Manager, never in the connection string', () => {
    const env = containerEnv(t, 'costlive-pilot-api');
    expect(JSON.stringify(env.ConnectionStrings__Db)).not.toMatch(/Password=/i);
    t.hasResourceProperties('AWS::ECS::TaskDefinition', {
      Family: 'costlive-pilot-api',
      ContainerDefinitions: [Match.objectLike({ Secrets: [Match.objectLike({ Name: 'PGPASSWORD' })] })],
    });
  });
});

describe('restore runbook', () => {
  it('points api and migrate at a restored instance with dbHostOverride', () => {
    const t = synth({ dbHostOverride: 'restored.abc.us-east-1.rds.amazonaws.com' });
    for (const family of ['costlive-pilot-api', 'costlive-pilot-migrate']) {
      expect(JSON.stringify(containerEnv(t, family).ConnectionStrings__Db)).toContain('Host=restored.abc.us-east-1.rds.amazonaws.com;');
    }
  });
});

describe('api service', () => {
  it('runs exactly one task without Redis, whatever apiDesiredCount says', () => {
    const t = synth({ enableRedis: false, apiDesiredCount: 3 });
    t.hasResourceProperties('AWS::ECS::Service', { ServiceName: 'costlive-pilot-api', DesiredCount: 1 });
    t.resourceCountIs('AWS::ElastiCache::ReplicationGroup', 0);
  });

  it('scales out only with Redis, and then gets the backplane settings', () => {
    const t = synth({ enableRedis: true, apiDesiredCount: 3 });
    t.hasResourceProperties('AWS::ECS::Service', { ServiceName: 'costlive-pilot-api', DesiredCount: 3 });
    t.hasResourceProperties('AWS::ElastiCache::ReplicationGroup', { TransitEncryptionEnabled: true, AtRestEncryptionEnabled: true });
    expect(containerEnv(t, 'costlive-pilot-api').Redis__KeyPrefix).toBe('costlive-pilot');
  });

  it('starts with zero tasks on the first deploy', () => {
    const t = synth({ firstDeploy: true });
    t.hasResourceProperties('AWS::ECS::Service', { ServiceName: 'costlive-pilot-api', DesiredCount: 0 });
    t.hasResourceProperties('AWS::ECS::Service', { ServiceName: 'costlive-pilot-web', DesiredCount: 0 });
  });

  it('runs on ARM64 Fargate with sign-in and one trusted proxy hop', () => {
    const t = synth();
    t.hasResourceProperties('AWS::ECS::TaskDefinition', {
      Family: 'costlive-pilot-api',
      RuntimePlatform: { CpuArchitecture: 'ARM64', OperatingSystemFamily: 'LINUX' },
    });
    const env = containerEnv(t, 'costlive-pilot-api');
    expect(env).toMatchObject({
      ASPNETCORE_ENVIRONMENT: 'Production',
      Auth__Mode: 'Oidc',
      Auth__Authority: 'https://example-tenant.authkit.app',
      Auth__ClientId: 'client_test',
      ForwardedHeaders__Enabled: 'true',
      ForwardedHeaders__ForwardLimit: '1',
    });
    expect(env).not.toHaveProperty('Auth__Audience'); // empty optional settings stay unset
  });

  it('has a one-off migrate task running --migrate from the API image', () => {
    const t = synth();
    t.hasResourceProperties('AWS::ECS::TaskDefinition', {
      Family: 'costlive-pilot-migrate',
      ContainerDefinitions: [Match.objectLike({ Command: ['--migrate'] })],
    });
  });
});

describe('load balancer', () => {
  it('keeps WebSockets open for at least 120 s', () => {
    const t = synth();
    t.hasResourceProperties('AWS::ElasticLoadBalancingV2::LoadBalancer', {
      Scheme: 'internet-facing',
      LoadBalancerAttributes: Match.arrayWith([{ Key: 'idle_timeout.timeout_seconds', Value: '300' }]),
    });
    expect(() => synth({ albIdleTimeoutSeconds: 60 })).toThrow(/albIdleTimeoutSeconds/);
  });

  it('routes /api/* and /hubs/* to the api, everything else to web', () => {
    const t = synth();
    const tgs = t.findResources('AWS::ElasticLoadBalancingV2::TargetGroup');
    const id = (port: number) => Object.entries(tgs).find(([, r]) => (r as Resource).Properties.Port === port)![0];
    t.hasResourceProperties('AWS::ElasticLoadBalancingV2::TargetGroup', { Port: 8080, HealthCheckPath: '/api/health/ready' });
    t.hasResourceProperties('AWS::ElasticLoadBalancingV2::TargetGroup', { Port: 80, HealthCheckPath: '/' });
    t.hasResourceProperties('AWS::ElasticLoadBalancingV2::ListenerRule', {
      Conditions: [{ Field: 'path-pattern', PathPatternConfig: { Values: ['/api/*', '/hubs/*'] } }],
      Actions: [{ Type: 'forward', TargetGroupArn: { Ref: id(8080) } }],
    });
    t.hasResourceProperties('AWS::ElasticLoadBalancingV2::Listener', {
      DefaultActions: [{ Type: 'forward', TargetGroupArn: { Ref: id(80) } }],
    });
  });

  it('is HTTP-only without a domain', () => {
    const t = synth();
    t.resourceCountIs('AWS::ElasticLoadBalancingV2::Listener', 1);
    t.hasResourceProperties('AWS::ElasticLoadBalancingV2::Listener', { Port: 80, Protocol: 'HTTP' });
    t.resourceCountIs('AWS::CertificateManager::Certificate', 0);
  });

  it('serves HTTPS with an ACM certificate and redirects HTTP when a domain is given', () => {
    const t = synth({ domainName: 'app.example.com', hostedZoneId: 'Z0000000EXAMPLE', hostedZoneName: 'example.com' });
    t.hasResourceProperties('AWS::CertificateManager::Certificate', { DomainName: 'app.example.com', ValidationMethod: 'DNS' });
    t.hasResourceProperties('AWS::ElasticLoadBalancingV2::Listener', {
      Port: 443,
      Protocol: 'HTTPS',
      Certificates: [Match.anyValue()],
    });
    t.hasResourceProperties('AWS::ElasticLoadBalancingV2::Listener', {
      Port: 80,
      DefaultActions: [Match.objectLike({ Type: 'redirect', RedirectConfig: Match.objectLike({ Protocol: 'HTTPS', Port: '443' }) })],
    });
    t.hasResourceProperties('AWS::ElasticLoadBalancingV2::ListenerRule', {
      Conditions: [{ Field: 'path-pattern', PathPatternConfig: { Values: ['/api/*', '/hubs/*'] } }],
    });
    t.hasResourceProperties('AWS::Route53::RecordSet', { Name: 'app.example.com.', Type: 'A' });
    expect(containerEnv(t, 'costlive-pilot-api')).toMatchObject({ App__PublicUrl: 'https://app.example.com' });
  });
});

describe('web', () => {
  it('allows the OIDC issuer origin in the CSP', () => {
    expect(containerEnv(synth(), 'costlive-pilot-web').AUTH_ORIGIN).toBe('https://example-tenant.authkit.app');
    expect(authOrigin('https://auth.example.com/tenant/x')).toBe('https://auth.example.com');
    expect(authOrigin('')).toBe('');
  });
});
