# CostLive

See what your building costs while you design it.

CostLive connects to Revit and shows the live construction cost of the model (total, $/SF, breakdown by UniFormat division, top cost drivers, unpriced elements), updating within a second of every change. Architects get cost feedback during design instead of weeks later from an estimator or contractor.

## Status

Planning complete, no code yet. Start at [docs/PLAN.md](docs/PLAN.md).

## Docs

- [Build plan](docs/PLAN.md): milestones, tasks, done criteria
- [Use cases](docs/use-cases.md): personas, workflows, UC1–UC9
- [Architecture](docs/architecture.md): decisions and why
- Specs: [contracts](docs/specs/01-contracts.md) · [cost engine](docs/specs/02-cost-engine.md) · [database](docs/specs/03-database.md) · [API](docs/specs/04-api.md) · [dashboard](docs/specs/05-dashboard.md) · [Revit connector](docs/specs/06-connector.md) · [fake Revit](docs/specs/07-fake-revit.md) · [deploy](docs/specs/08-deploy.md)

## Stack

C# (.NET 8 / .NET 10) · ASP.NET Core + SignalR · PostgreSQL 17 + EF Core · React + TypeScript + Vite · Docker
