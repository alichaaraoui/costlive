---
name: change-contracts
description: Safely change a message or DTO shared by the Revit connector, API, fake driver and dashboard in CostLive (CostLive.Contracts + web/src/types/contracts.ts + SchemaVersion + spec 01). Use whenever a field, record or hub method in the contracts changes.
---

# Change the contracts

The contract is `src/CostLive.Contracts` (C#) mirrored by `web/src/types/contracts.ts` (TS), documented in `docs/specs/01-contracts.md`. Connectors in the field update slowly, so contract changes need care.

## 1. Classify the change

| Change | Kind | Version |
|---|---|---|
| Add an optional field (with a default / nullable) | Additive | stays |
| Add a new hub method or event | Additive | stays |
| Add a supported category or `Params` key | Additive | stays |
| Rename or remove a field, change its type, units or meaning | Breaking | bump `SchemaVersion.Current` |
| Make an optional field required | Breaking | bump |
| Rename a hub method or event | Breaking | bump |

If unsure, treat it as breaking.

## 2. Additive change

1. Edit the record in `CostLive.Contracts` with a default value so old senders still deserialize.
2. Mirror it in `web/src/types/contracts.ts` as an optional property.
3. Update spec 01.
4. Update producers and consumers (connector, fake driver, API pipeline, dashboard) as needed.
5. Tests: a JSON round-trip test that deserializes a payload **without** the new field.

## 3. Breaking change

1. Bump `SchemaVersion.Current`; keep `SchemaVersion.MinSupported` at the old value.
2. Keep the old shape as `V{n}` records in `CostLive.Contracts/Legacy/` and add a translator `V{n} → current` in the API (`Live/ContractTranslator.cs`). The hub picks it based on the connection's `Hello.SchemaVersion`.
3. Update spec 01 §2 with the version history line: `v2 (date): what changed, why`.
4. Update `web/src/types/contracts.ts` and `SCHEMA_VERSION`.
5. Update the fake driver to send the new version, and add a test that a v{n} client still works.
6. Raise `MinSupported` only in a separate, later change, once no supported connector release sends the old version.

## 4. Always

- One commit containing C#, TS, spec 01 and tests. The commit message starts with `contracts:`.
- JSON options identical on hub and REST (spec 01 §1). Don't add per-property converters without updating the spec.
- `dotnet build` (all projects, including the connector) and `npm run build` must pass, so the TS mirror and C# agree.
