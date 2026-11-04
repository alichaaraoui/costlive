// Pilot settings for the CostLivePilot stack (docs/deploy-aws.md §6). Every value comes from CDK context:
// infra/cdk.json holds the committed pilot defaults (no secrets), and `-c key=value` on the command line overrides
// them (deploy.yml passes image tags, sign-in settings and the domain that way, from GitHub variables).
import type { Node } from 'constructs';

export interface CostLiveConfig {
  /** Short lowercase prefix for resource names. */
  namePrefix: string;
  /** Environment label used in names and tags. */
  environmentName: string;

  /** Public host name, e.g. app.example.com. Empty = HTTP-only on the load balancer's own DNS name (smoke tests only). */
  domainName: string;
  /** Route 53 hosted zone for domainName: when set, the certificate is DNS-validated and an alias record is created. */
  hostedZoneId: string;
  hostedZoneName: string;
  /** Existing ACM certificate (same region) instead of creating one. */
  certificateArn: string;

  /** Image tags in the stack's ECR repositories (deploy.yml: the commit sha). */
  apiImageTag: string;
  webImageTag: string;
  /** First deploy only: create everything with zero running tasks, so the images can be pushed to the new repositories. */
  firstDeploy: boolean;

  /** ElastiCache Redis for the SignalR backplane + project leases. Required before more than one API task (spec 08 §7). */
  enableRedis: boolean;
  /** API tasks. Ignored (forced to 1) while enableRedis is false. */
  apiDesiredCount: number;

  dbInstanceType: string;
  dbAllocatedStorageGb: number;
  dbMaxAllocatedStorageGb: number;
  /** Automated backup retention, 1–35 days; point-in-time restore works anywhere inside it. */
  dbBackupRetentionDays: number;
  /**
   * Restore runbook (docs/deploy-aws.md §10): endpoint of a database restored next to the stack's own instance. When
   * set, the api and migrate tasks connect there instead (same credentials, same security group). Empty = normal.
   */
  dbHostOverride: string;
  logRetentionDays: number;
  /** ALB idle timeout; must stay above the SignalR keep-alive and long enough for WebSockets (>= 120 s). */
  albIdleTimeoutSeconds: number;

  /** M11 sign-in (spec 04 §6): OIDC issuer, e.g. https://<name>.authkit.app. The API refuses to start without it. */
  authAuthority: string;
  authClientId: string;
  authAudience: string;
  authJwksUri: string;
  authIssuer: string;

  /** Optional OTLP endpoint for traces/metrics (spec 08 §8); empty = no export. */
  otlpEndpoint: string;
  otlpProtocol: string;

  /** Connector update channel served by GET /api/connector/latest (spec 06 §13). */
  connectorLatestVersion: string;
  connectorDownloadUrl: string;
  connectorMinSupported: string;
}

export const defaultConfig: CostLiveConfig = {
  namePrefix: 'costlive',
  environmentName: 'pilot',
  domainName: '',
  hostedZoneId: '',
  hostedZoneName: '',
  certificateArn: '',
  apiImageTag: 'bootstrap',
  webImageTag: 'bootstrap',
  firstDeploy: false,
  enableRedis: false,
  apiDesiredCount: 1,
  dbInstanceType: 't4g.micro',
  dbAllocatedStorageGb: 20,
  dbMaxAllocatedStorageGb: 100,
  dbBackupRetentionDays: 7,
  dbHostOverride: '',
  logRetentionDays: 30,
  albIdleTimeoutSeconds: 300,
  authAuthority: '',
  authClientId: '',
  authAudience: '',
  authJwksUri: '',
  authIssuer: '',
  otlpEndpoint: '',
  otlpProtocol: '',
  connectorLatestVersion: '',
  connectorDownloadUrl: '',
  connectorMinSupported: '',
};

/** Reads every key of CostLiveConfig from context; `-c` values arrive as strings, so booleans and numbers are parsed. */
export function readConfig(node: Node): CostLiveConfig {
  const out: Record<string, unknown> = {};
  for (const [key, fallback] of Object.entries(defaultConfig)) {
    const raw: unknown = node.tryGetContext(key);
    if (raw === undefined || raw === null) {
      out[key] = fallback;
    } else if (typeof fallback === 'boolean') {
      out[key] = raw === true || String(raw).toLowerCase() === 'true';
    } else if (typeof fallback === 'number') {
      const n = Number(raw);
      if (!Number.isFinite(n)) throw new Error(`Context ${key} must be a number, got "${String(raw)}"`);
      out[key] = n;
    } else {
      out[key] = String(raw).trim();
    }
  }
  return validate(out as unknown as CostLiveConfig);
}

export function validate(c: CostLiveConfig): CostLiveConfig {
  if (!/^[a-z][a-z0-9-]{2,11}$/.test(c.namePrefix)) throw new Error('namePrefix: 3–12 lowercase letters, digits or dashes');
  if (!/^[a-z][a-z0-9-]{1,11}$/.test(c.environmentName)) throw new Error('environmentName: 2–12 lowercase letters, digits or dashes');
  if (c.albIdleTimeoutSeconds < 120 || c.albIdleTimeoutSeconds > 4000) throw new Error('albIdleTimeoutSeconds: 120–4000 (WebSockets)');
  if (c.dbBackupRetentionDays < 1 || c.dbBackupRetentionDays > 35) throw new Error('dbBackupRetentionDays: 1–35');
  if (c.apiDesiredCount < 1) throw new Error('apiDesiredCount: at least 1');
  if ((c.hostedZoneId === '') !== (c.hostedZoneName === '')) throw new Error('hostedZoneId and hostedZoneName go together');
  if ((c.hostedZoneId !== '' || c.certificateArn !== '') && c.domainName === '') {
    throw new Error('hostedZoneId / certificateArn need domainName');
  }
  if (c.authAuthority !== '' && !/^https:\/\//.test(c.authAuthority)) throw new Error('authAuthority must be an https:// URL');
  return c;
}

/** Origin of the OIDC issuer for the web container's CSP connect-src (AUTH_ORIGIN), or '' with no issuer. */
export function authOrigin(authority: string): string {
  return authority === '' ? '' : new URL(authority).origin;
}
