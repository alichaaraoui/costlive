# Deploying CostLive to AWS

Pilot deployment: ECS Fargate (web + api, ARM64/Graviton) behind an Application Load Balancer, RDS for PostgreSQL 17, Secrets Manager, CloudWatch Logs, ECR, optional ElastiCache for Redis. Everything is one CDK stack, `CostLivePilot`, in `infra/` (TypeScript, AWS CDK v2); `.github/workflows/deploy.yml` builds the images, migrates and deploys. Design: spec 08 §6–11.

Status: `npm run synth` and the infra tests pass (CI runs both). Nothing has been deployed yet.

## 1. What you need

- An AWS account (§3) and the AWS CLI v2 (`brew install awscli`).
- Node 22+ (for the CDK, `cd infra && npm ci`).
- Admin rights on the GitHub repo `alichaaraoui/costlive`.
- A WorkOS account (§5) before the first real deploy: the API refuses to start without an OIDC issuer.
- Optional but needed for sign-in: a domain name (§7). Without one the stack serves plain HTTP on the load balancer's own name, which is fine for a smoke test but not for OIDC sign-in.

## 2. What gets created

```
                         Internet
                            │  HTTPS :443 (HTTP :80 → redirect)
                 ┌──────────▼───────────┐
                 │ Application LB        │  TLS (ACM), idle timeout 300 s (WebSockets)
                 │ /api/*, /hubs/*  ─────┼──────────────┐
                 │ everything else ──┐   │              │
                 └───────────────────┼───┘              │
   public subnets (2 AZs, no NAT)    │                  │
                 ┌───────────────────▼──┐   ┌───────────▼───────────┐
                 │ web (Fargate ARM64)  │   │ api (Fargate ARM64)    │  :8080, 1 task (more only with Redis)
                 │ nginx + dashboard :80│   │ ASP.NET Core + SignalR │  health: /api/health/ready
                 └──────────────────────┘   └──────┬──────────┬─────┘
   isolated subnets                                 │ 5432 TLS │ 6379 TLS (optional)
                                          ┌─────────▼──┐  ┌────▼──────────────┐
                                          │ RDS PG 17   │  │ ElastiCache Redis │
                                          │ db.t4g.micro│  │ cache.t4g.micro   │
                                          └─────────────┘  └───────────────────┘
   + migrate task definition (API image, `--migrate`), ECR costlive-api / costlive-web,
     Secrets Manager (DB admin credentials, Redis AUTH token), CloudWatch log groups /costlive/pilot/{api,web,migrate}
```

- **One proxy hop to the API.** The ALB sends `/api/*` and `/hubs/*` (REST, SignalR negotiate and WebSockets) straight to the api target group, so the API trusts exactly one `X-Forwarded-For` entry: `ForwardedHeaders__ForwardLimit=1`. The ALB appends the address it saw to `X-Forwarded-For` and sets `X-Forwarded-Proto`; anything a client puts to the left of that entry is ignored. The api security group accepts traffic only from the ALB, so nobody can reach the API around it. nginx in the web container is not on the API's path on AWS (its `/api` and `/hubs` locations point at a dead address, `API_UPSTREAM=http://127.0.0.1:9`).
- **No NAT gateway.** Tasks run in public subnets with a public IP so they can pull from ECR and reach Secrets Manager, CloudWatch Logs and the OIDC issuer. Inbound traffic is closed by their security groups (only from the ALB). A NAT gateway would cost about $33/month per AZ plus $0.045/GB; the public addresses cost $3.65/month each (§9). Move tasks to private subnets with a NAT gateway (or VPC endpoints) when compliance asks for it.
- **Database.** Encrypted gp3 storage, not publicly accessible, deletion protection on, automated backups kept 7 days with point-in-time restore, a final snapshot if the stack is deleted. Only the api and migrate tasks can connect. The admin password lives in a Secrets Manager secret that RDS generated; the tasks get it as `PGPASSWORD` (Npgsql uses it when the connection string has no password), so the connection string in the task definition holds no secret.
- **Redis** (off by default, spec 08 §7). Without it the api service is pinned to one task whatever `apiDesiredCount` says. With it: TLS in transit, encryption at rest, an AUTH token in Secrets Manager; the API task assembles `Redis__ConnectionString` from the endpoint and the token at start.
- **IAM.** The task roles have no permissions (the app calls no AWS APIs). The task execution roles can pull their own ECR repository, write their own log group and read only the secrets they are given.

## 3. One-time AWS account setup

1. **Create the account** at aws.amazon.com → Create an AWS account (needs a card; choose the paid plan, or the free plan if offered and switch later). Use an email you keep for the root user only.
2. **Lock down the root user:** sign in as root → top right account menu → Security credentials → Multi-factor authentication → Assign MFA device (a passkey or authenticator app). Do not create access keys for root. From here on root is used only for billing-level emergencies.
3. **Create your everyday admin user with IAM Identity Center** (region `us-east-1`, the region used below):
   - Console → IAM Identity Center → Enable (it creates an organization for the account).
   - Users → Add user → your name and email → accept the email invite, set a password and register MFA.
   - Permission sets → Create → Predefined → `AdministratorAccess` (session 8 h is fine).
   - AWS accounts → select your account → Assign users or groups → your user → `AdministratorAccess`.
   - Note the **AWS access portal URL** on the Identity Center dashboard (`https://d-xxxxxxxxxx.awsapps.com/start`).
4. **Configure the CLI** with that user (no long-lived keys on your Mac):

```bash
aws configure sso --profile costlive-admin
#   SSO session name: costlive
#   SSO start URL:    https://d-xxxxxxxxxx.awsapps.com/start
#   SSO region:       us-east-1
#   scopes:           (default)
#   then pick the account and AdministratorAccess; CLI default region us-east-1, output json
aws sso login --profile costlive-admin
aws sts get-caller-identity --profile costlive-admin     # shows your account id → <ACCOUNT_ID>
export AWS_PROFILE=costlive-admin AWS_REGION=us-east-1
```

5. **Budget alert** right away (§9).

## 4. CDK bootstrap and the GitHub deploy role

**Bootstrap** creates the CDK's staging bucket and deployment roles in the account and region (once):

```bash
cd infra && npm ci
npx cdk bootstrap aws://<ACCOUNT_ID>/us-east-1
```

(By default CloudFormation deploys with an administrator execution role. To narrow it later, re-run bootstrap with `--cloudformation-execution-policies <policy arn>`.)

**GitHub OIDC provider** (lets Actions get short-lived AWS credentials; no access keys stored in GitHub):

```bash
aws iam create-open-id-connect-provider \
  --url https://token.actions.githubusercontent.com \
  --client-id-list sts.amazonaws.com
# Older CLI versions insist on a thumbprint; AWS no longer checks it for GitHub, so any value works, e.g.
#   --thumbprint-list 6938fd4d98bab03faadb97b34396831e3780aea1
```

**Deploy role**, trusted only for this repo's `pilot` environment:

```bash
ACCOUNT_ID=$(aws sts get-caller-identity --query Account --output text)

cat > /tmp/costlive-trust.json <<EOF
{
  "Version": "2012-10-17",
  "Statement": [{
    "Effect": "Allow",
    "Principal": { "Federated": "arn:aws:iam::${ACCOUNT_ID}:oidc-provider/token.actions.githubusercontent.com" },
    "Action": ["sts:AssumeRoleWithWebIdentity", "sts:TagSession"],
    "Condition": {
      "StringEquals": {
        "token.actions.githubusercontent.com:aud": "sts.amazonaws.com",
        "token.actions.githubusercontent.com:sub": "repo:alichaaraoui/costlive:environment:pilot"
      }
    }
  }]
}
EOF

cat > /tmp/costlive-deploy-policy.json <<EOF
{
  "Version": "2012-10-17",
  "Statement": [
    { "Sid": "CdkDeploy", "Effect": "Allow", "Action": "sts:AssumeRole",
      "Resource": "arn:aws:iam::${ACCOUNT_ID}:role/cdk-hnb659fds-*" },
    { "Sid": "ReadStack", "Effect": "Allow", "Action": "cloudformation:DescribeStacks",
      "Resource": "arn:aws:cloudformation:us-east-1:${ACCOUNT_ID}:stack/CostLivePilot/*" },
    { "Sid": "EcrLogin", "Effect": "Allow", "Action": "ecr:GetAuthorizationToken", "Resource": "*" },
    { "Sid": "EcrPush", "Effect": "Allow",
      "Action": ["ecr:BatchCheckLayerAvailability", "ecr:InitiateLayerUpload", "ecr:UploadLayerPart",
                 "ecr:CompleteLayerUpload", "ecr:PutImage", "ecr:BatchGetImage", "ecr:GetDownloadUrlForLayer",
                 "ecr:DescribeImages"],
      "Resource": "arn:aws:ecr:us-east-1:${ACCOUNT_ID}:repository/costlive-*" },
    { "Sid": "MigrateTask", "Effect": "Allow",
      "Action": ["ecs:DescribeTaskDefinition", "ecs:RegisterTaskDefinition", "ecs:DescribeTasks",
                 "ecs:DescribeServices", "ecs:RunTask"],
      "Resource": "*" },
    { "Sid": "PassTaskRoles", "Effect": "Allow", "Action": "iam:PassRole",
      "Resource": "arn:aws:iam::${ACCOUNT_ID}:role/CostLivePilot-*",
      "Condition": { "StringEquals": { "iam:PassedToService": "ecs-tasks.amazonaws.com" } } },
    { "Sid": "MigrateLogs", "Effect": "Allow", "Action": "logs:GetLogEvents",
      "Resource": "arn:aws:logs:us-east-1:${ACCOUNT_ID}:log-group:/costlive/pilot/migrate:*" }
  ]
}
EOF

aws iam create-role --role-name costlive-github-deploy \
  --assume-role-policy-document file:///tmp/costlive-trust.json --max-session-duration 3600
aws iam put-role-policy --role-name costlive-github-deploy \
  --policy-name costlive-deploy --policy-document file:///tmp/costlive-deploy-policy.json
aws iam get-role --role-name costlive-github-deploy --query Role.Arn --output text   # → AWS_DEPLOY_ROLE_ARN
```

Everything else the deploy changes (VPC, RDS, ECS, ALB, …) is done by CloudFormation through the CDK bootstrap roles, which is why the role itself only needs `sts:AssumeRole` on them. If you deploy to another region, replace `us-east-1` in the policy.

## 5. GitHub setup

1. **Environment.** Repo → Settings → Environments → New environment `pilot` (optionally add yourself as a required reviewer so every deploy asks for approval). The deploy role trusts only jobs that run in this environment.
2. **Repository secret** (Settings → Secrets and variables → Actions → Secrets):

| Secret | Value |
|---|---|
| `AWS_DEPLOY_ROLE_ARN` | the role ARN from §4 |

3. **Repository variables** (same page, Variables tab):

| Variable | Required | Value |
|---|---|---|
| `AWS_REGION` | yes | `us-east-1` |
| `AUTH_AUTHORITY` | yes | WorkOS AuthKit domain, `https://<name>.authkit.app` |
| `AUTH_CLIENT_ID` | yes | WorkOS client id, `client_…` |
| `AUTH_AUDIENCE`, `AUTH_JWKS_URI`, `AUTH_ISSUER` | no | see WorkOS step 4 |
| `DOMAIN_NAME` | for HTTPS | e.g. `app.example.com` (§7) |
| `HOSTED_ZONE_ID`, `HOSTED_ZONE_NAME` | with Route 53 | e.g. `Z0123456789ABC`, `example.com` |
| `CERTIFICATE_ARN` | no | an existing ACM certificate in the same region instead of a new one |
| `ENABLE_REDIS` | no | `true` to add Redis (spec 08 §7) |
| `API_DESIRED_COUNT` | no | API tasks with Redis on (ignored without it) |
| `OTLP_ENDPOINT`, `OTLP_PROTOCOL` | no | OpenTelemetry collector for traces/metrics (spec 08 §8) |
| `DB_HOST_OVERRIDE` | no | only during a restore (§10) |

The workflow checks the required ones first and stops with the list of missing ones.

### WorkOS (sign-in)

1. WorkOS dashboard → create the environment (Staging first, then Production) → **AuthKit** on. Note the **AuthKit domain** (`https://<name>.authkit.app`) and the **Client ID** (`client_…`).
2. **Redirects**: add `https://<DOMAIN_NAME>/auth/callback` (and `http://localhost:5174/auth/callback` in Staging for local OIDC testing) as a redirect URI; sign-out redirect `https://<DOMAIN_NAME>/sign-in`. The dashboard is a public client (authorization code + PKCE, no secret).
3. **Access token claims**: the API needs `sub` (always there) and, to link and name users, `email` and `name`. Add them with a JWT template (`{"email": {{user.email}}, "name": "{{user.first_name}} {{user.last_name}}"}`). Without `email` a first sign-in still works but creates a user `<sub>@users.invalid` that invites can't match.
4. Repository variables: `AUTH_AUTHORITY` = the AuthKit domain, `AUTH_CLIENT_ID` = the client id. Leave `AUTH_AUDIENCE` empty unless the tokens carry an `aud` you want enforced. If the access tokens' `iss` is not the AuthKit domain (check one at jwt.io after the first sign-in), set `AUTH_JWKS_URI=https://api.workos.com/sso/jwks/<client id>` and `AUTH_ISSUER=<the iss value>` instead of relying on discovery.
5. First sign-in: the user lands on "Set up your firm" and becomes its owner; invite the rest from Settings → Team. Existing pilot data stays in "Demo Firm"; to give a real account access, invite its email from the Demo Firm owner (dev sign-in in a local copy of the database) or insert an `organization_members` row by hand.

The stack derives the web container's `AUTH_ORIGIN` (CSP `connect-src`) from `AUTH_AUTHORITY`, and sets `App__PublicUrl` and the CORS origin to `https://<DOMAIN_NAME>` (or the load balancer's `http://` name without a domain).

## 6. Settings (`infra/cdk.json` context)

Committed pilot defaults, no secrets. Anything can be overridden per run with `-c key=value`; deploy.yml passes the variables of §5 that way.

| Key | Pilot | When to change |
|---|---|---|
| `enableRedis` | `false` | Turn on before more than one API task (spec 08 §7). Without Redis the stack forces one API task. |
| `apiDesiredCount` | `1` | With Redis only. |
| `dbInstanceType` | `t4g.micro` | `t4g.small` / `m7g.large` when the pilot grows past a few firms. |
| `dbAllocatedStorageGb` / `dbMaxAllocatedStorageGb` | 20 / 100 | Storage auto-grows up to the max. |
| `dbBackupRetentionDays` | 7 | Up to 35; point-in-time restore works anywhere inside it. |
| `logRetentionDays` | 30 | Any CloudWatch retention value. |
| `albIdleTimeoutSeconds` | 300 | 120–4000; SignalR keep-alives (15 s) keep WebSockets open anyway. |
| `connectorLatestVersion` / `connectorDownloadUrl` / `connectorMinSupported` | empty | Set when a connector release is published (§11). |
| `apiImageTag` / `webImageTag` | `bootstrap` | Never by hand in cdk.json; deploy.yml passes the commit sha. A synth with the placeholder prints a warning. |

## 7. Domain and HTTPS

OIDC sign-in needs HTTPS (the dashboard's PKCE uses Web Crypto, which browsers expose only on secure origins), so a real pilot needs a domain. Three ways, from easiest:

- **Domain in Route 53** (registered there, or delegated to a Route 53 hosted zone; a hosted zone is $0.50/month): set `DOMAIN_NAME`, `HOSTED_ZONE_ID`, `HOSTED_ZONE_NAME`. The stack creates the ACM certificate with DNS validation and an alias record to the ALB. Nothing manual.
- **DNS elsewhere**: set only `DOMAIN_NAME`. During the deploy CloudFormation waits on the certificate; the validation CNAME is shown in the ACM console (Certificates → the pending one) and in the stack events. Add it at your DNS provider and the deploy continues (it times out after a few hours if you don't). After the deploy, add a CNAME from `DOMAIN_NAME` to the `LoadBalancerDnsName` stack output.
- **Existing certificate** in ACM (same region): set `DOMAIN_NAME` and `CERTIFICATE_ARN`, then the CNAME as above.

With a domain the ALB listens on 443 (TLS policy `ELBSecurityPolicy-TLS13-1-2-2021-06`) and redirects 80 to 443. Without one it listens on 80 only.

## 8. Deploy

**First deploy:** Actions → **Deploy (AWS)** → Run workflow (defaults: migrations on, runner `ubuntu-24.04-arm`).

What it does:
1. Checks the secret and variables.
2. Signs in to AWS with the deploy role (GitHub OIDC).
3. If the stack doesn't exist yet: `cdk deploy -c firstDeploy=true` creates everything with **zero running tasks** (the ECR repositories are part of the stack, so images can only be pushed after this). About 15 minutes, mostly RDS.
4. Builds `costlive-api` and `costlive-web` for `linux/arm64` and pushes them to ECR tagged with the commit sha (skipped if that tag already exists; tags are immutable).
5. Runs the migrate task (`dotnet CostLive.Api.dll --migrate` from the new API image, same subnets and security group as the API) and waits for it; a failed migration stops the deploy before anything changes.
6. `cdk deploy -c apiImageTag=<sha> -c webImageTag=<sha>`: CloudFormation rolls both services to the new images and waits until they are stable; the deployment circuit breaker rolls back tasks that never get healthy.
7. Waits for the services, then smoke-tests `<PublicUrl>/api/health/ready`.

The URL is the `PublicUrl` stack output (`https://<DOMAIN_NAME>`, or `http://costlive-pilot-<id>.us-east-1.elb.amazonaws.com`). Connectors use it as both `serverUrl` and `dashboardUrl`.

**Normal deploys:** the same button. From the second run on, step 3 is skipped.

**If the first deploy fails** and the stack ends in `ROLLBACK_COMPLETE`, delete it (CloudFormation console → `CostLivePilot` → Delete) and run again. If it ends in `ROLLBACK_FAILED` / `DELETE_FAILED` because the database had already been created with deletion protection: RDS console → the instance → Modify → turn off deletion protection → apply immediately, then delete the stack.

**By hand** (same result as step 6, from the repo root on your Mac with `AWS_PROFILE` set; always pass the image tags of images already in ECR, or the services would be pointed at the `bootstrap` placeholder):

```bash
export AUTH_AUTHORITY=https://<name>.authkit.app AUTH_CLIENT_ID=client_… DOMAIN_NAME=app.example.com
bash .github/scripts/cdk-deploy.sh -c apiImageTag=<sha> -c webImageTag=<sha>
# preview only (pass the same -c values the deploy would get):
(cd infra && npx cdk diff -c apiImageTag=<sha> -c webImageTag=<sha> -c authAuthority="$AUTH_AUTHORITY" -c authClientId="$AUTH_CLIENT_ID" -c domainName="$DOMAIN_NAME")
```

## 9. Cost estimate (pilot, USD per month, us-east-1 list prices as of late 2026)

| Item | Sizing | Approx. |
|---|---|---|
| Application Load Balancer | 730 h × $0.0225 + LCUs (a pilot stays well under 1 LCU on average) | $17–22 |
| Fargate: api | 0.5 vCPU / 1 GB ARM64, 1 task always on ($0.03238/vCPU-h, $0.00356/GB-h) | ~$14.40 |
| Fargate: web | 0.25 vCPU / 0.5 GB ARM64, 1 task | ~$7.20 |
| Fargate: migrate | a minute or two per deploy | < $0.10 |
| Public IPv4 addresses | $0.005/h each: 2 for the ALB (one per AZ) + 1 per running task | ~$14.60 |
| RDS PostgreSQL | db.t4g.micro single-AZ ($0.016/h) | ~$11.70 |
| RDS storage + backups | 20 GB gp3 ($0.115/GB); backup storage up to the database size is free | ~$2.30 |
| Secrets Manager | 1 secret ($0.40) + API calls at task start | ~$0.40 |
| CloudWatch Logs | $0.50/GB ingested, $0.03/GB-month stored; 1–4 GB/month | $0.50–2 |
| ECR | $0.10/GB-month, last 30 images per repository | $0.10–1 |
| Data transfer out | first 100 GB/month to the internet are free; then $0.09/GB | $0 |
| Route 53 (optional) | hosted zone + queries; ACM public certificates are free | ~$0.50 |
| **Total without Redis** | | **~$70–80** |
| ElastiCache Redis (optional) | cache.t4g.micro ($0.016/h) + its secret | + ~$12 |
| (not used) NAT gateway | would add $0.045/h per AZ + $0.045/GB | + $33–66 |

The single biggest lever is the ALB (~$20) and the public IPv4 charge (~$15). Fargate Spot would cut the task cost by ~70% but can interrupt the live connection; not worth it for the API. New accounts may get Free Tier credits; don't plan around them. Check the AWS Pricing Calculator before committing.

**Budget alert** (email at 80% of actual and 100% of forecast, $100/month):

```bash
ACCOUNT_ID=$(aws sts get-caller-identity --query Account --output text)
aws budgets create-budget --account-id "$ACCOUNT_ID" \
  --budget '{"BudgetName":"costlive-pilot","BudgetLimit":{"Amount":"100","Unit":"USD"},"TimeUnit":"MONTHLY","BudgetType":"COST"}' \
  --notifications-with-subscribers '[
    {"Notification":{"NotificationType":"ACTUAL","ComparisonOperator":"GREATER_THAN","Threshold":80,"ThresholdType":"PERCENTAGE"},
     "Subscribers":[{"SubscriptionType":"EMAIL","Address":"<you@example.com>"}]},
    {"Notification":{"NotificationType":"FORECASTED","ComparisonOperator":"GREATER_THAN","Threshold":100,"ThresholdType":"PERCENTAGE"},
     "Subscribers":[{"SubscriptionType":"EMAIL","Address":"<you@example.com>"}]}]'
```

(Or console → Billing and Cost Management → Budgets → Create budget → Monthly cost budget.) Everything in the stack is tagged `app=costlive`, `environment=pilot`; activate those as cost allocation tags (Billing → Cost allocation tags) to filter Cost Explorer by them.

## 10. Backup and restore runbook

**What is backed up.** RDS takes a daily automated snapshot and keeps transaction logs continuously; any second inside the retention window (7 days) can be restored, up to about 5 minutes ago (`LatestRestorableTime`). Deleting the stack leaves a final snapshot. Redis holds nothing that needs a backup (backplane messages and leases are ephemeral). The in-memory project state is rebuilt from Postgres on start.

**Point-in-time restore** (bad migration, deleted data). RDS always restores to a **new** instance; the original stays untouched.

```bash
out() { aws cloudformation describe-stacks --stack-name CostLivePilot --query "Stacks[0].Outputs[?OutputKey=='$1'].OutputValue" --output text; }
src=$(out DatabaseInstanceId)
read subnet_group sg <<<"$(aws rds describe-db-instances --db-instance-identifier "$src" \
  --query 'DBInstances[0].[DBSubnetGroup.DBSubnetGroupName,VpcSecurityGroups[0].VpcSecurityGroupId]' --output text)"
aws rds describe-db-instances --db-instance-identifier "$src" --query 'DBInstances[0].LatestRestorableTime'

# 1. Restore to a new instance in the same subnets and security group (so the API can reach it)
aws rds restore-db-instance-to-point-in-time \
  --source-db-instance-identifier "$src" \
  --target-db-instance-identifier "${src}-restore1" \
  --restore-time 2026-11-20T14:05:00Z \
  --db-instance-class db.t4g.micro \
  --db-subnet-group-name "$subnet_group" --vpc-security-group-ids "$sg" \
  --no-publicly-accessible --deletion-protection --copy-tags-to-snapshot
aws rds wait db-instance-available --db-instance-identifier "${src}-restore1"    # 10–20 minutes
restored=$(aws rds describe-db-instances --db-instance-identifier "${src}-restore1" --query 'DBInstances[0].Endpoint.Address' --output text)
echo "$restored"
```

2. **Switch the connection string**: set the repository variable `DB_HOST_OVERRIDE` to `$restored`, then Actions → Deploy (AWS) → Run workflow with **"Run EF migrations" off** (the restored database is already at the schema of its time; leave migrations to the next normal deploy). The stack points `ConnectionStrings__Db` of the api and migrate tasks at the restored host (same user, same password, which the restore keeps) and the API restarts, reloading every project from the restored data. By hand: `bash .github/scripts/cdk-deploy.sh -c dbHostOverride="$restored" -c apiImageTag=<running sha> -c webImageTag=<running sha>`.

Encryption carries over (the restore uses the source's key). Connected Revit connectors notice the older sequence numbers, get `ResyncRequested` and send a full snapshot, so live models catch up on their own.

3. **Afterwards**, either keep running on the restored instance (leave `DB_HOST_OVERRIDE` set; the stack's own instance keeps costing ~$14/month until you copy data back) or copy the data back into the stack's instance (`pg_dump` from the restored one, `pg_restore --clean` into the original, both from a task inside the VPC), clear `DB_HOST_OVERRIDE`, deploy, and delete the restored instance (turn off its deletion protection first).

**Manual snapshot** before risky operations (kept until you delete it):

```bash
aws rds create-db-snapshot --db-instance-identifier "$src" --db-snapshot-identifier "costlive-$(date +%F-%H%M)"
```

A snapshot restores the same way (`aws rds restore-db-instance-from-db-snapshot` with the same subnet group / security group flags), then step 2. To keep a copy outside this account or region, `aws rds copy-db-snapshot` (another region) or share it with another account (`modify-db-snapshot-attribute`). A logical `pg_dump` needs a network path into the isolated subnets (e.g. a temporary `postgres:17` task or an SSM port-forwarding host); not set up for the pilot.

**Region outage:** not covered for the pilot. Cross-region automated backup replication (`aws rds start-db-instance-automated-backups-replication`) adds it for the cost of the copied storage.

**Test the restore** once before real customers: restore to a new instance, point the stack at it with `DB_HOST_OVERRIDE`, open the dashboard, switch back, delete the test instance.

## 11. Connector releases

1. Bump `ConnectorVersion` in `src/CostLive.Connector.Revit/App.cs`.
2. `tools/package-connector.sh` → `artifacts/CostLive-Connector-<version>.zip` (Revit 2025 + 2026, installer scripts inside).
3. Publish the zip as a GitHub release asset (or any HTTPS location architects can reach, e.g. a public S3 object or CloudFront; a private repo's release assets need a GitHub login).
4. Set `connectorLatestVersion`, `connectorDownloadUrl` (and `connectorMinSupported` when an old connector must stop being used) in `infra/cdk.json` and deploy. Connectors show the banner on their next Revit start.

**Code signing (not done yet).** Unsigned DLLs work in Revit, but Revit 2025+ shows a security prompt for unsigned add-ins and SmartScreen warns about unsigned installers. Plan:
- Get an OV (or EV) code-signing certificate from a public CA. Since 2023 the private key must live in a hardware token or HSM, so in practice that means the CA's cloud signing service (for example DigiCert KeyLocker or SSL.com eSigner, both with CI integrations) or your own HSM-backed key. `jsign` can sign Authenticode with a key held in AWS KMS or CloudHSM, if the CA accepts that key (ask before buying). Expect roughly $200–500/year.
- Sign `CostLive.Connector.Revit.dll` (and `CostLive.Connector.Core.dll`, `CostLive.Contracts.dll`) with `signtool sign /fd SHA256 /tr <timestamp url> /td SHA256` (or `jsign`, which also runs on Linux) before zipping; sign the PowerShell scripts with `Set-AuthenticodeSignature` so they run under `AllSigned` policies.
- Then an MSI: WiX v5, `Scope="perUser"`, same layout as `Install-CostLive.ps1`, signed; WiX needs a Windows build machine (a `windows-latest` job).
- Later, Autodesk App Store listing (backlog 12) requires signing as well.

## 12. Day-2 operations

- Logs: `aws logs tail /costlive/pilot/api --follow` (JSON lines; CloudWatch Logs Insights parses the fields), same for `web` and `migrate`.
- Health: EC2 console → Target groups → the api / web group → Targets; ECS console → cluster `costlive-pilot` → services → Deployments and events.
- Traces and metrics: set `OTLP_ENDPOINT` to an OpenTelemetry collector or vendor endpoint (spec 08 §8). Nothing is exported by default.
- Roll back: re-run Deploy on an older commit with "Run EF migrations" off (its images are still in ECR, so the build is skipped). Migrations are forward-only: if the older code can't run on the newer schema, restore the database instead (§10).
- Rotate the database password: Secrets Manager → the `DatabaseSecret…` secret → Rotate (single-user rotation for RDS PostgreSQL), then restart the API (ECS → service → Update → Force new deployment) so new tasks read it.
- Tear down everything: empty and delete the two ECR repositories (`aws ecr delete-repository --repository-name costlive-api --force`, same for `costlive-web`), turn off deletion protection on the RDS instance, then `cd infra && npx cdk destroy CostLivePilot`. RDS keeps a final snapshot (storage cost) until you delete it.
