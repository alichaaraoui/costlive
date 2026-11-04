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
| id | uuid PK | |
| organization_id | uuid FK → organizations not null | |
| email | text not null unique | |
| display_name | text not null | |
| role | text not null | `owner` \| `member` \| `viewer` |
| created_at | timestamptz not null | |

Seeded but unused until auth (backlog 1).

### location_factors
| Column | Type | Notes |
|---|---|---|
| id | uuid PK | |
| region_code | text not null unique | e.g. `US-NAT`, `US-NC-CLT` |
| name | text not null | |
| factor | numeric(6,4) not null | 1.0000 = national |
| is_sample | boolean not null | |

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
| created_by | uuid FK → users null | null until auth (M11) |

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
| location_factor_id | uuid FK not null | |
| budget | numeric(14,2) null | |
| gfa_override_sf | double precision null | |
| design_stage | text not null default `SchematicDesign` | `Concept` \| `SchematicDesign` \| `DesignDevelopment` \| `ConstructionDocuments`; drives the estimate range (spec 02 §13) |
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
| revit_version | text null | |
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
| User | `demo@costlive.local`, owner |
| Location factors (SAMPLE) | `US-NAT` 1.0000, `US-NC-CLT` 0.9200, `US-NY-NYC` 1.3200, `US-CA-SF` 1.2800, `US-TX-AUS` 0.9400 |
| Cost library | `Sample Library 2026`, system (`organization_id` null), `is_sample = true`; version 1 (`…c101`, index date 2026-01-01, SAMPLE) with items = spec 02 appendix A |
| Mapping rules | Firm-wide rules for Demo Firm = spec 02 appendix B (ids 1–75: type, layer and finish rules) |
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

## 5. Row-level security (backlog 1, schema ready now)

Each request sets `SET LOCAL app.org_id = '<uuid>'` in its transaction. Policies on tenant tables: `organization_id = current_setting('app.org_id')::uuid` (through `project_id` joins for child tables). The API's DB role is not a table owner, so policies apply.
