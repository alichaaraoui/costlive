# Screenshots

## `prompts/`: every AI session

Each image shows the prompts I typed into Claude Code, in order with timestamps, the first lines of each AI reply, and the sub-agents the lead agent dispatched (with the model each ran on). The pages were rendered from Claude Code's own session logs (`~/.claude/projects/*/<session>.jsonl`) so that nothing was retyped or reconstructed. The same content as text: [docs/ai-workflow/prompt-log.md](../docs/ai-workflow/prompt-log.md).

| File | Session | SDLC phases |
|---|---|---|
| [01_planning-and-architecture.png](prompts/01_planning-and-architecture.png) | S01, 2026-10-25/26: idea, plan, use case study, stack challenged twice, plan-before-code, first build with 3 parallel agents | Planning, requirements, design, implementation |
| [02_audit-and-v2-build.png](prompts/02_audit-and-v2-build.png) | S02, 2026-11-03/04: audit, v2 plan, 5 parallel agents (M9–M13), Azure rejected → AWS, UI rejected → redesign | Planning, implementation, design iteration |
| [03_run-the-plugin.png](prompts/03_run-the-plugin.png) | S03, 2026-11-09: running the app | Testing (manual) |
| [04_run-the-app.png](prompts/04_run-the-app.png) | S04, 2026-11-17: running the app | Testing (manual) |
| [05_v3-market-and-data-plan.png](prompts/05_v3-market-and-data-plan.png) | S05, 2026-11-20: RAG/ML/security ideas, market and competitor test (Haiku research agents), data sources | Planning, requirements, security |
| [06_rhino-connector-spec.png](prompts/06_rhino-connector-spec.png) | S06, 2026-12-02: Rhino connector spec | Design |
| [07_submission-session.png](prompts/07_submission-session.png) | S07, 2026-12-06: submission prep, Rhino plug-in (M19) built and tested live, sample office and farmhouse, structural systems and New project, live Revit 2027 test in a Parallels VM, user guide | Requirements, design, implementation, testing, documentation |

## `app/`: the finished application

Captured on 2026-12-06 from the full stack running in Docker (`docker compose up`), with the fake Revit model streaming the Demo Building and its scripted changes. Viewport 1440 × 900.

| File | Screen |
|---|---|
| [01_sign-in.png](app/01_sign-in.png) | Sign in (local dev sign-in; production uses OIDC) |
| [02_overview-live.png](app/02_overview-live.png) | Overview: live total, likely range, delta since the last change, budget, cost by division |
| [03_breakdown.png](app/03_breakdown.png) | Breakdown by UniFormat division |
| [04_changes.png](app/04_changes.png) | Change history with the cost delta of each model edit |
| [05_options.png](app/05_options.png) | Design options: brick vs. metal panel on the east facade |
| [06_library-mapping.png](app/06_library-mapping.png) | Rate library and type mapping |
| [07_reports.png](app/07_reports.png) | Reports: estimate summary, milestones, PDF and Excel export |
| [08_settings.png](app/08_settings.png) | Settings: team, devices, share links |
| [09_tests-and-live-loop.png](app/09_tests-and-live-loop.png) | Terminal: test results and the fake Revit model moving the total |
| [10_new-project.png](app/10_new-project.png) | New project: name, stage, budget, cost library, then connect Revit or Rhino |
| [11_structural-systems.png](app/11_structural-systems.png) | Structure: the sample office priced as steel, mass timber, concrete and light wood frame, with carbon |
| [12_rhino-live-office.png](app/12_rhino-live-office.png) | Overview of the layered sample office streaming live from Rhino 8 |
| [13_revit-2027-live.jpg](app/13_revit-2027-live.jpg) | Revit 2027 in a Parallels VM: Snowdon Towers (5,589 elements) priced live next to the dashboard |

## `app/hd/`: high-resolution set

Captured on 2026-12-06 from the live demo recording. The dashboard shots are 3840 × 2400 (a 1920 × 1200 window at 2× pixel density, page zoom 125%). The Revit and Rhino shots are full-screen captures at 3420 px wide. Revit 2027 ran in a Parallels Windows VM on a Mac; the Windows activation watermark and the screen-edge highlight from the recording were removed.

| File | Screen |
|---|---|
| [01_projects.png](app/hd/01_projects.png) | Projects: every project, its live total and the tool it is connected to |
| [02_overview.png](app/hd/02_overview.png) | Overview of Snowdon Towers streaming from Revit 2027: $23.89M, likely range, budget |
| [03_overview-divisions.png](app/hd/03_overview-divisions.png) | Overview, cost by UniFormat division |
| [04_breakdown.png](app/hd/04_breakdown.png) | Breakdown by division |
| [05_breakdown-lines.png](app/hd/05_breakdown-lines.png) | Breakdown expanded: each line is a quantity from the model × a library rate |
| [06_structural-systems.png](app/hd/06_structural-systems.png) | Structure: the Rhino sample office priced as steel, mass timber, concrete and light wood frame, with carbon |
| [07_structural-tradeoffs.png](app/hd/07_structural-tradeoffs.png) | Structure: trade-offs and cost against carbon side by side |
| [08_design-options.png](app/hd/08_design-options.png) | Design options priced side by side (Demo Building) |
| [09_changes.png](app/hd/09_changes.png) | Changes: cost over time against the budget |
| [10_change-log.png](app/hd/10_change-log.png) | Change log of live Rhino edits (curtain panel and wall removed, then undone) |
| [11_library.png](app/hd/11_library.png) | Library: unit rates, cost index, location factor, Excel import |
| [12_reports.png](app/hd/12_reports.png) | Reports: client summary, milestones, PDF and Excel export |
| [13_settings.png](app/hd/13_settings.png) | Settings: design stage, escalation, location, floor area, markups |
| [14_new-project.png](app/hd/14_new-project.png) | New project: set the basics, then connect Revit or Rhino |
| [15_revit-color-by-cost.jpg](app/hd/15_revit-color-by-cost.jpg) | Revit 2027: Snowdon Towers colored by cost from the docked CostLive panel |
| [16_revit-after-delete.jpg](app/hd/16_revit-after-delete.jpg) | Revit 2027: after deleting a door the total drops on its own to $23.87M |
| [17_revit-after-undo.jpg](app/hd/17_revit-after-undo.jpg) | Revit 2027: after Undo the total is back to $23.89M |
| [18_rhino-color-by-cost.jpg](app/hd/18_rhino-color-by-cost.jpg) | Rhino 8: the layered sample office colored by cost, $9.56M |
| [19_rhino-live-edit.jpg](app/hd/19_rhino-live-edit.jpg) | Rhino 8: a curtain-wall panel deleted, the panel shows −$3,724 within seconds |
| [20_rhino-change-list.jpg](app/hd/20_rhino-change-list.jpg) | Rhino 8: the panel's list of recent changes |
