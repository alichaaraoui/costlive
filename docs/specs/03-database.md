# Spec 03: Database

PostgreSQL 17, accessed through EF Core (`Npgsql.EntityFrameworkCore.PostgreSQL`) from `src/CostLive.Api/Data`. Schema changes only through skill `ef-migration`.

## 1. Conventions

- snake_case names via `EFCore.NamingConventions` (`UseSnakeCaseNamingConvention()`).
- Primary keys: `uuid`, generated in the app with `Guid.CreateVersion7()` (time-ordered). High-volume append tables (`change_events`, `estimate_snapshots`, `audit_log`) use `bigint` identity.
- Money: `numeric(14,2)`. Rates: `numeric(12,4)`. Percents and factors: `numeric(6,4)`. Quantities: `double precision`.
- Timestamps: `timestamptz`, set by the app in UTC.
- Every tenant table has `organization_id` or reaches it through `project_id`. Repository methods always take the organization or project id; there are no unscoped queries.
- Deletes: hard delete for elements and mapping rules; everything else is append-only or updated in place.

## 2. Tables

### organizations
| Column | Type | Notes |
|---|---|---|
| id | uuid PK | |
| name | text not null | |
| slug | text not null unique | |
| created_at | timestamptz not null | |

### users
| Column | Type | Notes |
|---|---|---|
| id | uuid PK | dev tokens carry it as `sub` |
| organization_id | uuid FK → organizations **null** | deprecated in M11 (memberships replace it); not read; dropped in a later release |
| email | text not null unique | stored lower-case |
| display_name | text not null | |
| role | text **null** | deprecated in M11 (`organization_members.role`) |
| idp_subject | text null unique | M11: the identity provider's `sub`; set on the first OIDC sign-in (linked by email when a user with that email exists) |
| created_at | timestamptz not null | |

Users are global (one person, many firms). They are created and changed only through the owner connection (`SystemDb`: sign-in, invite accept); tenants can read their colleagues (RLS, §5).

### organization_members (M11)
| Column | Type | Notes |
|---|---|---|
| organization_id | uuid FK → organizations, cascade | PK part 1 |
| user_id | uuid FK → users, cascade | PK part 2; indexed |
| role | text not null | `owner` \| `architect` \| `viewer` (check constraint). Contractors (`gc`) never get a membership: they use share links |
| created_at | timestamptz not null | the oldest membership is the user's default organization |

### invites (M11)
| Column | Type | Notes |
|---|---|---|
| id | uuid PK | |
| organization_id | uuid FK, cascade | |
| email | text not null | lower-case; index `(organization_id, email)` |
| role | text not null | `owner` \| `architect` \| `viewer` |
| token_hash | text not null unique | SHA-256 hex of `cli_…`; the token itself is only in the link |
| created_at, expires_at | timestamptz not null | 14 days |
| created_by, accepted_by | uuid FK → users null, set null | |
| accepted_at, revoked_at | timestamptz null | a new invite to the same address revokes the pending one |

### device_tokens (M11)
| Column | Type | Notes |
|---|---|---|
| id | uuid PK | |
| organization_id | uuid FK, cascade | |
| project_id | uuid FK → projects null, cascade | null = any project of the organization |
| name | text not null | ≤ 80, e.g. "Ali's workstation" |
| token_hash | text not null unique | SHA-256 hex of `cld_…` (32 random bytes): high entropy, so a fast hash is enough |
| prefix | text not null | first 10 characters, shown in lists |
| created_at | timestamptz not null | |
| created_by | uuid FK → users null | |
| last_used_at | timestamptz null | written at most once a minute |
| revoked_at | timestamptz null | revoked tokens never authenticate again |

### share_links (M11, UC8)
| Column | Type | Notes |
|---|---|---|
| id | uuid PK | |
| organization_id | uuid FK, cascade | |
| project_id | uuid FK → projects, cascade | indexed |
| label | text not null | e.g. the contractor's company; default author name for their comments |
| token_hash | text not null unique | SHA-256 hex of `cls_…`; shown once, so a lost link is replaced, not recovered |
| prefix | text not null | |
| can_comment, can_propose_rates | boolean not null | |
| expires_at | timestamptz null | null = never |
| created_at, last_used_at, revoked_at | timestamptz | |
| created_by | uuid FK → users null | |

### project_comments (M11)
| Column | Type | Notes |
|---|---|---|
| id | uuid PK | |
| organization_id | uuid FK not null | |
| project_id | uuid FK, cascade | index `(project_id, created_at)` |
| target_kind | text not null | `project` \| `division` \| `line` (check) |
| target_code | text null | division code or cost item code |
| body | text not null | ≤ 2,000 |
| author_name | text not null | |
| author_kind | text not null | `member` \| `guest` |
| author_user_id | uuid FK → users null | members |
| share_link_id | uuid FK → share_links null | guests |
| created_at | timestamptz not null | |

### rate_proposals (M11)
| Column | Type | Notes |
|---|---|---|
| id | uuid PK | |
| organization_id | uuid FK not null | |
| project_id | uuid FK, cascade | index `(project_id, created_at)` |
| cost_item_code, description, unit | text not null | copied from the pinned version at proposal time |
| current_rate | numeric(12,4) not null | the rate pricing the project then (override or library) |
| proposed_rate | numeric(12,4) not null | > 0 |
| note | text null | |
| status | text not null | `pending` \| `accepted` \| `rejected` (check) |
| author_name, author_kind, author_user_id, share_link_id | | as comments |
| created_at | timestamptz not null | |
| decided_at | timestamptz null | |
| decided_by | uuid FK → users null | |
| decided_by_name | text null | |
| decision_note | text null | |

### project_rate_overrides (M11)
| Column | Type | Notes |
|---|---|---|
| id | uuid PK | |
| project_id | uuid FK, cascade | unique `(project_id, cost_item_code)` |
| cost_item_code | text not null | |
| rate | numeric(12,4) not null | replaces the pinned version's rate for this project (`PricingContextLoader`) |
| note | text null | |
| source_proposal_id | uuid FK → rate_proposals null, set null | |
| created_at | timestamptz not null | |
| created_by | uuid FK → users null | |

A code the pinned version doesn't have is ignored (the row stays, so pinning back restores it).

### location_factors
| Column | Type | Notes |
|---|---|---|
| id | uuid PK | |
| region_code | text not null unique | e.g. `US-NAT`, `US-NC-CLT` |
| name | text not null | |
| factor | numeric(6,4) not null | 1.0000 = national; the engine multiplies every rate by it |
| is_sample | boolean not null | |
| state | text null | LP4: two-letter state, for grouping in the picker |
| labor_factor | numeric(6,4) null | LP4: BLS OEWS labor factor (spec 12 §5.2) |
| labor_share | numeric(6,4) null | LP4: share of cost that is labor, used for `factor` |
| basis | text null | LP4: `metro` \| `state` (spec 12 §5.2 fallback) |
| coverage | numeric(6,3) null | LP4: trade employment covered |
| source_note | text null | LP4: e.g. `BLS OEWS May 2025` |

LP4 metro rows (`region_code` `US-CBSA-<cbsa>`, `is_sample` false) come from `data/silver/labor_location_factors/<year>.csv` through migration `MarketData`: `factor = round(labor_share × labor_factor + (1 − labor_share) × 1.00, 4)` with `labor_share` 0.40 (spec 12 §5.1; materials and equipment not adjusted). The 5 SAMPLE rows stay for existing projects.

### cost_index_values (LP4)
| Column | Type | Notes |
|---|---|---|
| series_id | text not null | e.g. `WPUIP2312301`, `CIU2012300000000I` |
| period | date not null | first day of the month (quarterly series: first month of the quarter) |
| value | numeric(12,4) not null | |

PK `(series_id, period)`. Reference data (no `organization_id`, no RLS), public domain (BLS). Loaded by migration `MarketData` from the bronze files (spec 12 §10); a newer load is a new data migration generated by `tools/data/export_market_migration.py`.

### cost_libraries
| Column | Type | Notes |
|---|---|---|
| id | uuid PK | |
| organization_id | uuid FK null | null = system library visible to all |
| name | text not null | |
| source | text not null | `sample` \| `firm` \| `contractor` \| `licensed` |
| is_sample | boolean not null | drives `EstimateDto.IsSampleData` |
| currency | char(3) not null default `USD` | |
| based_on_library_id | uuid FK → cost_libraries null | M10: the shared library an organization library was copied from on its first import |
| created_at | timestamptz not null | |

A library's items live in **versions** (M10). The shared SAMPLE library (`organization_id` null) is never changed by an import: importing against it creates, on commit, the organization's own library (`source = firm`, `based_on_library_id` = SAMPLE, firm-wide mapping rules copied) and every later import against either becomes a new version of that copy.

### cost_library_versions (M10)
| Column | Type | Notes |
|---|---|---|
| id | uuid PK | SAMPLE v1 = `00000000-0000-0000-0000-00000000c101` |
| cost_library_id | uuid FK not null, cascade | |
| version | int not null | 1, 2, 3… per library; unique `(cost_library_id, version)` |
| cost_index_date | date not null | rates are current as of this date; escalation starts here (spec 02 §17). SAMPLE v1: 2026-01-01 |
| source_note | text not null | e.g. `Imported from firm-rates.xlsx` |
| is_sample | boolean not null | any item's notes contain `SAMPLE`; drives `EstimateDto.IsSampleData` (with the library flag) |
| created_at | timestamptz not null | |
| created_by | uuid FK → users null | the importing user (M11; null before) |

Immutable: rows and their items are never updated or deleted. A project pins exactly one version (`projects.cost_library_version_id`); "upgrade" = pin a newer one, which re-prices through the pricing-change path (spec 04 §4).

### rate_imports (M10)
| Column | Type | Notes |
|---|---|---|
| id | uuid PK | the preview id |
| organization_id | uuid FK not null | |
| cost_library_id | uuid FK not null, cascade | library the sheet was uploaded against (may be SAMPLE) |
| base_version_id | uuid null | version the preview was diffed against; commit refuses if the target moved on |
| file_name | text not null | |
| mode | text not null | `replace` \| `merge` (spec 04 §7.2) |
| cost_index_date | date not null | |
| source_note | text not null | |
| payload | jsonb not null | the `RateImportPreview` returned to the dashboard (parsed rows, issues, diff) |
| created_at | timestamptz not null | |
| created_by | uuid FK → users null | |
| committed_version_id | uuid FK → cost_library_versions null, set null | set once; a second commit is a 409 |

Index `(organization_id, created_at)`. Kept for audit; previews older than a day can be purged (not automated yet).

### cost_items
| Column | Type | Notes |
|---|---|---|
| id | uuid PK | |
| cost_library_id | uuid FK not null, cascade | denormalized from the version, indexed |
| cost_library_version_id | uuid FK → cost_library_versions not null, cascade | M10 |
| code | text not null | unique per version |
| uniformat | text not null | |
| description | text not null | |
| unit | text not null | `SF` \| `CY` \| `LF` \| `EA` \| `GSF` |
| rate | numeric(12,4) not null | |
| waste_factor | numeric(6,4) not null default 0 | |
| carbon_factor | numeric(12,4) null | kgCO2e (A1–A3) per unit; null = unknown (spec 02 §12). Sample values are SAMPLE |
| notes | text null | |

Unique `(cost_library_version_id, code)` (M10; was `(cost_library_id, code)`).

### projects
| Column | Type | Notes |
|---|---|---|
| id | uuid PK | |
| organization_id | uuid FK not null | |
| name | text not null | |
| building_type | text null | e.g. `mixed-use` |
| cost_library_id | uuid FK not null | |
| cost_library_version_id | uuid FK → cost_library_versions not null, restrict | M10: the pinned version that prices the project |
| escalation_midpoint | date null | M10: midpoint of construction (spec 02 §17) |
| escalation_rate | numeric(6,4) null | M10: annual rate; both set or both null (API-enforced) |
| escalation_basis | text not null default `flat` | LP4: `flat` \| `market` (spec 02 §17); check `ck_projects_escalation_basis` |
| location_factor_id | uuid FK not null | |
| budget | numeric(14,2) null | |
| gfa_override_sf | double precision null | |
| design_stage | text not null default `SchematicDesign` | `Concept` \| `SchematicDesign` \| `DesignDevelopment` \| `ConstructionDocuments`; drives the estimate range (spec 02 §13) |
| design_stage_set_by_user | boolean not null default false | M19: set by `PATCH designStage`. While false, the project's first model connecting from Rhino moves the stage to `Concept` (spec 04 §3, spec 11 §0) |
| budget_near_percent | numeric(6,4) not null default 0.03 | budget "near" band, fraction (spec 02 §13) |
| current_revision | bigint not null default 0 | |
| created_at, updated_at | timestamptz not null | |

### markups
| Column | Type | Notes |
|---|---|---|
| id | uuid PK | |
| project_id | uuid FK not null, cascade | |
| name | text not null | |
| percent | numeric(6,4) not null | |
| sort_order | int not null | |

### mapping_rules
| Column | Type | Notes |
|---|---|---|
| id | bigint identity PK | engine tie-break uses it |
| organization_id | uuid FK not null | |
| project_id | uuid FK null | null = firm-wide rule |
| cost_library_id | uuid FK not null | rules belong to a library's codes |
| category | text not null | |
| type_name_equals | text null | |
| type_name_contains | text null | |
| family_name_contains | text null | |
| param_key | text null | |
| param_value | text null | |
| material_contains | text null | layer rules: layer material contains; finish rules: finish text contains (spec 02 §10) |
| layer_function | text null | layer rules only: `Structure` \| `Substrate` \| `Insulation` \| `Finish1` \| `Finish2` \| `Membrane` \| `StructuralDeck` |
| room_finish | text null | finish rules only: `Floor` \| `Wall` \| `Ceiling` \| `Base` |
| quantity_source | text not null | `Area` \| `Volume` \| `Length` \| `Count` |
| cost_item_code | text not null | |
| priority | int not null | |
| created_by | uuid FK → users null | |
| created_at | timestamptz not null | |

Check constraints: `(param_key is null) = (param_value is null)`; `layer_function is null or material_contains is not null`; `room_finish is null or room_finish in ('Floor', 'Wall', 'Ceiling', 'Base')`. Index `(organization_id, cost_library_id)`. Rules used for a project = firm-wide rules for the project's library + that project's rules.

Type, layer and finish rules share this table (kind = spec 02 §1): one priority and tie-break space, one rule API and one audit trail. A separate layer-rule table would duplicate all three for two extra columns. Kind-specific validation (categories, quantity sources) is the engine's `PricingContext.Validate()`, run whenever a project's rules are loaded.

### models
| Column | Type | Notes |
|---|---|---|
| id | uuid PK | |
| project_id | uuid FK not null, cascade | |
| model_key | text not null | `ProjectInformation.UniqueId` |
| title | text not null | |
| revit_version | text null | Rhino sends `rhino-8.x` |
| host | text not null default `Revit` | M19: `Revit` \| `Rhino` (check `ck_models_host`), from `ConnectorHello.Host` (spec 01 §9); rows from before M19 are Revit |
| connector_version | text null | |
| last_sequence | bigint not null default 0 | |
| last_seen_at | timestamptz null | |

Unique `(project_id, model_key)`.

### elements
| Column | Type | Notes |
|---|---|---|
| model_id | uuid FK not null, cascade | PK part 1 |
| key | text not null | PK part 2 (Revit UniqueId) |
| project_id | uuid not null | denormalized for queries |
| element_id | bigint not null | |
| category | text not null | |
| family_name | text not null | |
| type_name | text not null | |
| level | text null | |
| phase | text null | |
| is_demolished | boolean not null | |
| design_option | text null | |
| design_option_set | text null | option set name (spec 01 §7.3) |
| option_kind | text not null | `Main` \| `Primary` \| `Secondary` |
| area_sf, volume_cf, length_lf | double precision not null | |
| count | int not null | |
| params | jsonb null | |
| layers | jsonb null | `LayerDto[]` (spec 01 §7.1), null without a compound structure |
| updated_at | timestamptz not null | |

PK `(model_id, key)`. Indexes `(project_id)`, `(project_id, category, type_name)`.

### change_events
| Column | Type | Notes |
|---|---|---|
| id | bigint identity PK | |
| project_id | uuid FK not null | |
| model_id | uuid FK null | null for pricing changes (rule or rate edits) |
| revision | bigint not null | project revision after this change |
| sequence | bigint null | connector sequence |
| kind | text not null | `snapshot` \| `delta` \| `pricing` |
| description | text not null | |
| upsert_count, removed_count | int not null | |
| delta_cost | numeric(14,2) not null | total after − total before |
| total_after | numeric(14,2) not null | |
| at | timestamptz not null | |

Index `(project_id, at desc)`.

### estimate_snapshots
| Column | Type | Notes |
|---|---|---|
| id | bigint identity PK | |
| project_id | uuid FK not null | |
| revision | bigint not null | |
| computed_at | timestamptz not null | |
| direct_cost, total_cost | numeric(14,2) not null | |
| gfa_sf | double precision not null | |
| cost_per_sf | numeric(14,2) null | |
| payload | jsonb not null | full `EstimateDto` |

Written at most once per 10 s per project (latest state wins), plus always after a snapshot push. Index `(project_id, computed_at desc)`.

### audit_log
| Column | Type | Notes |
|---|---|---|
| id | bigint identity PK | |
| organization_id | uuid not null | |
| user_id | uuid null | |
| at | timestamptz not null | |
| entity | text not null | e.g. `mapping_rule`, `project`, `markup` |
| entity_id | text not null | |
| action | text not null | `create` \| `update` \| `delete` |
| before, after | jsonb null | |

Written for every change to rules, rates, markups and project settings; M10 adds `cost_library_version` (create, on import commit) and `milestone` (create).

### estimate_milestones (M10)
| Column | Type | Notes |
|---|---|---|
| id | uuid PK | |
| project_id | uuid FK not null, cascade | |
| name | text not null | ≤ 120 chars |
| stage | text not null | `Concept` \| `SchematicDesign` \| `DesignDevelopment` \| `ConstructionDocuments` \| `Custom` |
| revision | bigint not null | project revision frozen |
| total_cost | numeric(14,2) not null | |
| cost_per_sf | numeric(14,2) null | |
| cost_library_version_id | uuid FK null, set null | version that priced it |
| payload | jsonb not null | the full `EstimateDto` as it stood: comparisons and exports read it, never re-price |
| frozen_at | timestamptz not null | |
| frozen_by | uuid FK → users null | |

Index `(project_id, frozen_at)`. Frozen rows are never updated.

### benchmarks (M10)
| Column | Type | Notes |
|---|---|---|
| id | uuid PK | fixed ids `…0f0001`–`…0f000b` |
| building_type | text not null unique | e.g. `mixed-use`; matched to `projects.building_type` ignoring case and punctuation |
| name | text not null | |
| low_per_sf, median_per_sf, high_per_sf | numeric(14,2) not null | national $/SF of GFA; the API multiplies by the project's location factor |
| is_sample | boolean not null | all seeded rows are SAMPLE |
| source_note | text not null | |

Reference data like `location_factors` (no `organization_id`). Seeded by migration `RatesAndReporting` (`HasData`, values in `Data/SampleBenchmarks.cs`): illustrative round numbers, not from any licensed source.

## 3. Seed data (Development and tests)

Idempotent `DbSeeder.SeedAsync()`, keyed on fixed GUIDs so ids are stable across machines:

| Entity | Value |
|---|---|
| Organization | `Demo Firm`, slug `demo`, id `00000000-0000-0000-0000-00000000d001` |
| Users (M11) | `demo@costlive.local` "Demo User", **owner** of Demo Firm (`…a001`); `architect@costlive.local` "Avery Architect", **architect** (`…a002`). Both sign in with dev sign-in |
| Location factors (SAMPLE) | `US-NAT` 1.0000, `US-NC-CLT` 0.9200, `US-NY-NYC` 1.3200, `US-CA-SF` 1.2800, `US-TX-AUS` 0.9400 |
| Cost library | `Sample Library 2026`, system (`organization_id` null), `is_sample = true`; version 1 (`…c101`, index date 2026-01-01, SAMPLE) with items = spec 02 appendix A |
| Mapping rules | Firm-wide rules for Demo Firm = spec 02 appendix B (ids 1–79: type, layer and finish rules; 76–79 the M19 `Mass *` rules) |
| Project | `Demo Building`, id `00000000-0000-0000-0000-00000000b001`, `mixed-use`, SAMPLE v1 pinned, no escalation, Charlotte factor, budget `10,500,000.00`, `SchematicDesign`, near band 0.03 (the fake building's base total is ≈ $9.90M, so it is Under and adding Level 5 goes Over; M3–M8 used 9,800,000.00 against ≈ $9.56M) |
| Markups | spec 02 defaults |

## 4. Migrations

- Code-first; one migration per milestone change, named for the change (`Initial`, `AddAuditLog`…).
- Development: applied on startup (`Database.MigrateAsync()`), then seed.
- Other environments: migration bundle (`dotnet ef migrations bundle`) run by the deploy step. Never auto-migrate in production.

| Migration | Milestone | Schema | Data |
|---|---|---|---|
| `Initial` | M2 | all tables above as of M2 | none (the seeder fills an empty database) |
| `EstimateDepth` | M9 | `cost_items.carbon_factor`; `projects.design_stage`, `projects.budget_near_percent`; `mapping_rules.material_contains`, `layer_function`, `room_finish` + 2 check constraints; `elements.layers`, `elements.design_option_set` | Existing databases only (guarded by `WHERE EXISTS` on the sample library / Demo Firm): SAMPLE carbon factors on existing items, `D20.ALW` $14 → $9/GSF, 45 new SAMPLE items, rule 1 → `B2020.24`, 46 new firm rules (identity ids in appendix order), Demo Building budget 9.8M → 10.5M. A fresh database gets the same data from `DbSeeder`. Tested by `Estimate_depth_migration_upgrades_an_m8_database` |
| `RatesAndReporting` | M10 | new tables `cost_library_versions`, `rate_imports`, `estimate_milestones`, `benchmarks`; `cost_items.cost_library_version_id` (unique `(version, code)` replaces `(library, code)`); `cost_libraries.based_on_library_id`; `projects.cost_library_version_id`, `escalation_midpoint`, `escalation_rate` | Every existing library becomes its own version 1 (SAMPLE gets the fixed `…c101`, index date 2026-01-01; others their `created_at` date); items and projects point at it. 11 SAMPLE benchmarks (`HasData`, so fresh databases get them too). Tested by `Rates_and_reporting_migration_upgrades_an_m9_database` |
| `AccountsAndSharing` | M11 | new tables `organization_members`, `invites`, `device_tokens`, `share_links`, `project_comments`, `rate_proposals`, `project_rate_overrides`; `users.idp_subject` (unique); `users.organization_id` and `users.role` become nullable (deprecated). Then hand-written SQL (`…AccountsAndSharing.Rls.cs`): role `costlive_app` (NOLOGIN, created if missing, granted to the migrating user), table/sequence privileges + default privileges, function `app_current_org()`, RLS policies (§5) | Every existing user's `organization_id`/`role` becomes a membership (`member` → `architect`); Demo Firm gains the architect user (guarded by `WHERE EXISTS`). Tested by `Accounts_and_sharing_migration_upgrades_an_m10_database` |
| `RhinoHost` | M19 | `models.host` (not null, default `Revit`, check `ck_models_host`); `projects.design_stage_set_by_user` (not null, default false) | Existing models become Revit; projects whose stage is not `SchematicDesign` get `design_stage_set_by_user = true` (only a user can have changed it). Demo Firm gains the 4 SAMPLE `Mass *` rules of spec 02 appendix B (76–79, identity ids, skipped if a firm rule with the same category and keyword exists; guarded by `WHERE EXISTS`). Tested by `Rhino_host_migration_upgrades_an_m11_database` |

| `MarketData` | LP4 | `location_factors.state`, `labor_factor`, `labor_share`, `basis`, `coverage`, `source_note`; new table `cost_index_values`; `projects.escalation_basis` | 393 OEWS May 2025 metro factors; index values for `WPUIP2312301` and `CIU2012300000000I` (2015 on). Same data in fresh and existing databases (no `DbSeeder` part). Tested by `Market_data_migration_loads_reference_data` |

## 5. Row-level security (M11)

Defense in depth behind the API's own checks (spec 04 §6.3): a query that forgets its organization filter still can't read or write another tenant's rows.

- **Who is subject to it.** The API's tenant connections run `SET ROLE costlive_app` (a non-owner role) and `set_config('app.organization_id', <caller's org or ''>, false)` on every open (`TenantConnectionInterceptor`). Migrations, seeding and identity lookups use `SystemDb`: the login role, which owns the tables, so RLS doesn't apply (no `FORCE ROW LEVEL SECURITY`). Superusers bypass RLS anyway, which is why the app drops to `costlive_app` rather than relying on the login.
- **Key.** `app_current_org()` = `NULLIF(current_setting('app.organization_id', true), '')::uuid`. Unset → null → no tenant rows.
- **Policies** (`tenant` = `FOR ALL USING … WITH CHECK …`; `tenant_read` = `FOR SELECT`):

| Tables | Policy |
|---|---|
| `projects`, `mapping_rules`, `rate_imports`, `audit_log`, `organization_members`, `invites`, `device_tokens`, `share_links`, `project_comments`, `rate_proposals` | `organization_id = app_current_org()` |
| `markups`, `models`, `change_events`, `estimate_snapshots`, `estimate_milestones`, `project_rate_overrides` | `project_id IN (SELECT id FROM projects)` (itself filtered) |
| `organizations` | `id = app_current_org()` |
| `cost_libraries` | read: `organization_id IS NULL OR = app_current_org()`; write: `= app_current_org()` (SAMPLE is read-only to tenants) |
| `cost_library_versions`, `cost_items` | read: library visible; write: library owned by the tenant |
| `users` | read only: `id IN (SELECT user_id FROM organization_members)`; no write policy |
| `elements` | **none**: snapshots are written with `COPY FROM`, which Postgres refuses on RLS tables. Elements are only reached through a model and project the tenant can already see |
| `location_factors`, `benchmarks`, `cost_index_values` | none (reference data) |

**Trade-offs.**
- `SET ROLE` can be undone by `RESET ROLE` from SQL injected into the app's own connection. RLS protects against forgotten filters and query bugs, not against arbitrary SQL. A separate login per role would close that, at the cost of a second secret; `Database:AppRole` can be emptied when the connection string already logs in as a non-owner.
- One extra round trip per connection open, so with pooling it is per query outside transactions. It is acceptable at this scale (the live pipeline holds one connection per commit).
- The in-memory `ProjectStateStore` is shared across tenants, so the hub and REST checks are the primary guard there. RLS covers everything that reaches Postgres.
- Background work with no request (none today) would run with no tenant and see nothing; such work must enter `TenantContext` or use `SystemDb` deliberately.

Test: `Row_level_security_hides_rows_without_the_tenant_setting`.
