# Security

CostLive holds a firm's live building estimates, its negotiated rates and its contractors' proposals. A leak of any of these hurts a firm commercially, so security rules were written into the AI's context ([CLAUDE.md](../CLAUDE.md) hard rules 2, 7 and 8) before any code existed, and every rule below is backed by a test or a config check. Data ownership, retention and training use are in [spec 09: data governance](specs/09-data-governance.md).

## Threat model

| Asset | Threat | Control |
|---|---|---|
| A firm's estimates and rates | Another firm reads them (a missing `WHERE organization_id`) | Authorization helper on every route + Postgres row-level security (below) |
| The Revit model | Design geometry leaves the firm | The connector sends quantities, type names and a few parameters only, never geometry (hard rule 2, spec 01) |
| Connector credential on an office PC | Token stolen or the PC is lost | Named device tokens: shown once, stored as SHA-256, revocable, last-used time shown |
| Contractor share link | Link forwarded or leaked | Scoped to one project, expires (30 days by default), separate comment/propose flags, revocable |
| User accounts | Password theft | No passwords in CostLive: sign-in is OIDC (WorkOS planned) with authorization code + PKCE |
| The API | Abuse, oversized uploads | Rate limits and request body limits (M12) |
| The dashboard | XSS, clickjacking | Content-Security-Policy `default-src 'self'; script-src 'self'`, security headers in nginx (`web/security-headers.conf`) |
| Secrets | Committed to git | `.env` and secrets are git-ignored; `.env.example` holds names only; production secrets live in AWS Secrets Manager (`docs/deploy-aws.md`) |
| Sample cost data | Mistaken for real prices | SAMPLE label on the dashboard, the library and every export (hard rule 8) |
| Licensed cost data | Copyright breach | No RSMeans or other licensed data in the repo (hard rule 8) |

## Authentication

- **Users:** OIDC JWT validation against any issuer; the dashboard uses authorization code + PKCE (`oidc-client-ts`). Bearer tokens work the same way for REST, SignalR and the connector.
- **Dev sign-in:** in Development only, the API signs its own tokens for seeded users so tests, the fake driver and the demo run without an identity provider. The API **refuses to start** with dev sign-in outside Development, and production requires an OIDC issuer (test `Dev_mode_is_refused_outside_development_and_production_needs_oidc`).
- **Connector:** a device token pasted once into the Revit add-in. Revit has no browser flow worth trusting, and a device token can be revoked per machine.

## Authorization and tenant isolation

Three layers, so that one mistake does not leak a firm's data:

1. **One helper on every route.** `RequireMember` / `ForProject` resolve the organization from the credential, never from the request. A request for another firm's project returns **404**, not 403, so it doesn't reveal that the project exists. At startup the API refuses an unguarded project route (test `Every_project_route_declares_its_access`).
2. **SignalR hub filter.** The same check applies to every hub method (test `Hub_methods_are_refused_across_organizations`).
3. **Postgres row-level security.** Each connection drops to the non-owner role `costlive_app` and sets `app.organization_id`; RLS policies hide every row of another firm even if a query forgets its filter (test `Row_level_security_hides_rows_without_the_tenant_setting`). `elements` stays outside RLS because `COPY` cannot write to RLS tables; it is reached only through a guarded `project_id` (spec 03 §5).

Roles: owner > architect > viewer. Role changes apply on the next request because roles are read from the database, not baked into the token (test `Roles_limit_writes_select_and_heatmap`).

## Tests that prove it

All in `tests/CostLive.Api.Tests/AccountsAndSharingApiTests.cs`, run against a real Postgres via Testcontainers in CI:

- `Requests_without_a_credential_are_401_except_public_endpoints`
- `Another_organization_gets_404_on_every_project_route`
- `Another_organization_cannot_see_libraries_or_imports`
- `Hub_methods_are_refused_across_organizations`
- `Roles_limit_writes_select_and_heatmap`
- `Every_project_route_declares_its_access`
- `Row_level_security_hides_rows_without_the_tenant_setting`
- `Device_tokens_connect_the_connector_and_can_be_revoked`
- `Share_link_permissions_expiry_and_revocation`

## Data handling and AI

- Firm data trains only that firm's models. Pooled benchmarks are opt-in aggregates of at least 5 firms and 10 projects per figure (spec 09, v3 rule 3).
- The engine owns every number. Planned ML and LLM features may pick, rank and explain, but a code check rejects any figure that doesn't come from an engine run or a cited record (v3 rule 2). This prevents a hallucinated price from reaching a client.
- Imported documents (sub quotes, specs) are treated as data, never instructions; a planted-prompt-injection test is part of the RAG milestone (M18).
- nginx logs omit tokens (`token-free nginx logs`, M11), and telemetry exports nothing unless an OTLP endpoint is set.

## Security decisions made while working with AI

- The first architecture put all firms in one database with application-level filters and deferred row-level security until after the prototype (requirement R4 in [architecture.md](architecture.md)). M11 added RLS as defense in depth, so a forgotten filter can't leak a firm's data.
- The AI deployed to Azure by default; Ali rejected Azure and the deployment moved to AWS (prompt log session 02). Secrets handling was reviewed again for the AWS stack.
- Security was raised explicitly before the v3 AI features ("security guardrails of course are a big thing to, is data being shared and trained on and such"), which led to spec 09 being written **before** any data, ML or RAG code (v3 rule 1).

## Dependency vulnerabilities

Builds treat NuGet audit warnings as errors (`Directory.Build.props`), so a dependency with a known vulnerability stops CI. This happened on 2026-12-06: advisory GHSA-wr8v-9x5q-ggcm (CVE-2026-114147, ASP.NET Core denial of service) was published against `Microsoft.AspNetCore.SignalR.StackExchangeRedis` 10.0.14, and the restore failed. All ASP.NET Core packages moved to 10.0.15, the first patched version, in the same release train. The Docker images use the floating `10.0` runtime tag, so they pick up runtime patches on rebuild.

## Known gaps

- OIDC has been tested with the dev issuer only; it has not yet run against a real WorkOS tenant.
- No external penetration test or dependency-audit gate in CI yet.
- Invite links are returned in the API response; no email is sent, so the inviter must share the link over a trusted channel.
- One API instance holds live state in memory; the Redis backplane exists but has not run in production.
