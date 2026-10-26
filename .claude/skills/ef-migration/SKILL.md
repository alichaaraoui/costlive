---
name: ef-migration
description: Add, review and apply an EF Core migration for the CostLive Postgres database, and keep docs/specs/03-database.md in sync. Use for any change to entities, columns, indexes, constraints or seeded reference data.
---

# EF Core migration

DbContext: `src/CostLive.Api/Data/CostLiveDbContext.cs`. Migrations: `src/CostLive.Api/Data/Migrations/`. Tool: local `dotnet-ef` (tool manifest in the repo root, `dotnet tool restore` if missing).

## 1. Steps

1. Update spec 03 first: the table, column, type, nullability, index and why.
2. Change the entity and its `IEntityTypeConfiguration` (types per spec 03 §1: money `numeric(14,2)`, rates `numeric(12,4)`, percents `numeric(6,4)`).
3. Make sure Postgres is up: `docker compose up -d db`.
4. Create the migration with a descriptive name:
   ```bash
   dotnet ef migrations add AddBudgetAlerts --project src/CostLive.Api --output-dir Data/Migrations
   ```
5. **Review the generated file** before applying:
   - no unexpected `DropTable` / `DropColumn` (renames often generate drop + add: replace with `RenameColumn`);
   - new non-null columns on existing tables have a default or a backfill step;
   - large tables: indexes on `elements` or `change_events` → consider `CREATE INDEX CONCURRENTLY` via `migrationBuilder.Sql(..., suppressTransaction: true)`.
6. Apply locally: `dotnet ef database update --project src/CostLive.Api` (or just run the API in Development).
7. Run `dotnet test`: API tests start a fresh Testcontainers Postgres and apply all migrations from zero.
8. Commit the migration, model snapshot, entity changes and spec 03 together.

## 2. Rules

- Never edit a migration that has been applied anywhere other than your own machine. Add a new one.
- Never delete migrations. To undo, add a migration that reverts.
- Seed/reference data changes after `Initial` (sample library, location factors): use `migrationBuilder.InsertData/UpdateData` or SQL in a migration, so every environment gets the same data. `DbSeeder` only fills an empty database.
- Removing a column takes two releases: first stop using it in code, then drop it.
- Undo the last migration **only if unapplied elsewhere**: `dotnet ef migrations remove --project src/CostLive.Api`.

## 3. Reset the local database

```bash
docker compose down -v && docker compose up -d db
```

This deletes all local data (the volume). Only for your own machine.

## 4. When local `dotnet ef` crashes (BadImageFormatException)

Generate the migration inside the SDK container on a scratch copy and copy the files back:

```bash
docker run --rm -v "$PWD":/src:ro -v "$PWD/src/CostLive.Api/Data":/out mcr.microsoft.com/dotnet/sdk:10.0 sh -c '
  mkdir /work && cd /src && tar --exclude=./web --exclude="*/bin" --exclude="*/obj" --exclude=./.git -cf - . | tar -xf - -C /work
  cd /work && dotnet tool restore && dotnet restore src/CostLive.Api
  dotnet ef migrations add <Name> --project src/CostLive.Api --output-dir Data/Migrations
  cp src/CostLive.Api/Data/Migrations/* /out/Migrations/'
```

Then review and apply as in §1 (the API applies migrations on startup in Development).
