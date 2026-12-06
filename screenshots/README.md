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
| [07_submission-session.png](prompts/07_submission-session.png) | S07, 2026-12-06: preparing this submission, CI failure found and fixed, Sonnet rubric review | Testing, documentation |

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
