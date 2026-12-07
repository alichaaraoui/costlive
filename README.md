# CostLive

**See what your building costs while you design it.**

Final project, AI-Assisted Software Engineering · Ali Chaaraoui · December 2026

**▶ Demo video (46 s):** [watch it here](docs/media/costlive-demo.mp4). CostLive running live in Revit 2027 and Rhino 8, then the web dashboard, recorded in real time.

[![CostLive demo: Snowdon Towers in Revit 2027 colored by cost, $23.89M in the CostLive panel. Click to play the video.](docs/media/costlive-demo-poster.jpg)](docs/media/costlive-demo.mp4)

![CostLive overview: live total, budget and cost by division](screenshots/app/02_overview-live.png)

---

## 1. Project overview

**CostLive** connects to Autodesk Revit and Rhino and shows the live construction cost of the building model, updated within a second of every change. Today architects get cost feedback weeks after they design, from a cost consultant or a contractor; by then the decisions are drawn and expensive to undo. CostLive moves that feedback into the design itself, and helps with the decisions along the way: steel or mass timber, which option, are we still on budget.

**Using it:** the [user guide](docs/user-guide.md) walks through a whole project: start it, connect Rhino or Revit, design with the cost in view, compare structural systems, price everything, report and share.

**Main features**

| Feature | Screen |
|---|---|
| New project in one screen: name, type, stage, location, budget, then a device token and the Rhino or Revit connect steps | New project |
| Live total, $/SF, likely range for the design stage, and the delta since the last change | Overview |
| Breakdown by UniFormat division, every line traced to quantity × unit rate | Breakdown |
| Budget check with an alert the moment an edit crosses the line | Overview |
| Design options priced side by side (for example brick vs. metal panel) | Options |
| The same building priced as steel frame, mass timber, concrete flat plate and light wood frame, with carbon, footings and notes on depth, fire and schedule | Structure |
| Change history with the cost delta of every edit | Changes |
| Unpriced types listed and mapped once; rate library with Excel import and versions | Library |
| One-click PDF and Excel report that matches the dashboard to the cent | Reports |
| Contractor share link: comment and propose rates without an account | Review |
| Accounts, roles, firms isolated from each other; device tokens for the Revit add-in | Settings |
| Revit 2025/2026/2027 add-in with a docked panel, run live on Snowdon Towers in Revit 2027 ([spec 06 §11.1](docs/specs/06-connector.md)), plus a fake Revit model for testing on any OS | `src/CostLive.Connector.Revit`, `tools/CostLive.FakeRevit` |
| Rhino 8 plug-in (Mac and Windows): a box on a `Massing` layer becomes floors, facade, glazing and roof at the Concept stage; a layered model is priced element by element (sample 4-storey steel office and wood frame farmhouse, [screenshots](docs/screenshots/)) | `src/CostLive.Connector.Rhino`, [spec 11](docs/specs/11-rhino-connector.md) |

Full use cases (UC1–UC9), personas and user stories: [docs/use-cases.md](docs/use-cases.md) · [docs/requirements.md](docs/requirements.md).

### Run it (no Revit needed)

Requirements: Docker Desktop, and the .NET SDK 8+ for the fake Revit model.

```bash
docker compose up -d --build
```

Open http://localhost:8080 and choose **Demo User** under Dev sign-in (local only, no password). Then stream a sample 4-story building into it and watch the cost move:

```bash
dotnet run --project tools/CostLive.FakeRevit -- --server http://localhost:8080 --loop
```

You should see about **$9.9M (~$225/SF)**, then a scripted change every 4 seconds (facade swap, extra floor, deleted windows…). `http://localhost:8080/?demo=1` runs the dashboard on fixtures without the API. Stop with `docker compose stop`; reset data with `docker compose down -v`.

To use your own model, choose **New project** and follow the [user guide](docs/user-guide.md).

| Task | Command |
|---|---|
| .NET tests | `dotnet test CostLive.sln` |
| API tests in Docker | `tools/test-in-docker.sh tests/CostLive.Api.Tests/CostLive.Api.Tests.csproj` |
| Web tests | `cd web && npm install && npm test` |
| Dashboard with hot reload | `cd web && npm run dev` → http://localhost:5174 |
| Revit add-in (Windows) | `tools/install-connector.ps1 -RevitVersion 2025` (or `2026`, `2027`; `-BuildOutput` installs a build made on the Mac), see [user guide §4.2](docs/user-guide.md#42-revit-2025-2026-or-2027-windows) |
| Rhino 8 plug-in (macOS) | `tools/package-rhino.sh --install`, restart Rhino, run `CostLiveConnect` or open the CostLive panel; see [spec 11 §12](docs/specs/11-rhino-connector.md) |

---

## 2. Architecture summary

```
Revit ─ Connector (C#, net8/net10-windows) ─┐
Rhino ─ Plug-in (C#, Rhino 8, Mac/Windows) ──┼─SignalR /hubs/live─► API (ASP.NET Core, net10.0)
          change tracker, offline buffer,    │                      ├─ CostLive.Engine (pure C#, shared)
          docked panel with the dashboard    │                      ├─ ProjectStateStore (in-memory, per project)
                                             │                      └─ PostgreSQL 17 (EF Core, row-level security)
Browser ─ Web dashboard (React + TS + Vite) ──REST /api + SignalR──┘
```

1. The **Revit connector** or **Rhino plug-in** watches the model and sends only what changed: quantities, type names and a few parameters. **Geometry never leaves the model.**
2. The **API** re-prices only those elements with the **cost engine**, keeps the live estimate in memory, writes it through to Postgres, and pushes the new total to every open dashboard over SignalR.
3. The **dashboard** runs in the browser and, unchanged, inside the docked panel in Revit or Rhino.

**Technologies:** C# / .NET 8 and 10 · ASP.NET Core + SignalR · PostgreSQL 17 + EF Core · React + TypeScript + Vite + Tailwind · Docker · AWS CDK (ECS Fargate, RDS) · xUnit + Testcontainers · Vitest · GitHub Actions.

**Key design decisions** (all with rejected alternatives in [docs/architecture.md](docs/architecture.md)):

| Decision | Why |
|---|---|
| **One pure C# cost engine**, shared by the server and the connector | Revit's API is .NET-only, so the engine must be C#; a .NET server reuses it instead of re-implementing it, and both sides always agree |
| **Money is `decimal`**, never floating point | Every total must trace exactly to quantity × rate × factor |
| **Send deltas, price only what changed** | The < 1 s edit-to-dashboard target on large models and weak networks |
| **SignalR** for live updates | Official .NET and browser clients, reconnect built in, groups per project |
| **Versioned message contract** (`SchemaVersion`) | Connectors already installed in offices keep working with a newer server |
| **Postgres row-level security** on top of app-level checks | One forgotten `WHERE` can't leak one firm's estimate to another |
| **Fake Revit driver** | Revit runs only on Windows; the whole live pipeline is developed and tested on a Mac |
| **AWS** (ECS Fargate + RDS, CDK) | Owner's choice after rejecting the AI's Azure default; carries WebSockets through the ALB |

### UI and UX design

The dashboard design is specified in [spec 05](docs/specs/05-dashboard.md): routes and information architecture (§4), a design system with color tokens for light and dark (§2), every loading, empty, offline and reconnecting state (§6), the embedded mode for Revit's docked panel (§7), and accessibility rules: WCAG AA contrast, color never the only signal, real buttons and links, focus rings (§11).

- **One number first, everything else on demand.** The overview leads with the total; the breakdown, options and history are one click away.
- **Color only for budget status.** Everything else is ink and greys, so an over-budget state can't be missed.
- **Same UI in the browser and inside Revit.** The panel is narrow, so the layout has to work at docked-panel width.
- **Iterated.** The first v2 design was rejected as "very overwelming for the eye" and "very claude looking". The current quiet design follows one rule: add nothing without removing something. Screens: [`/screenshots/app`](screenshots/app).

Specs: [contracts](docs/specs/01-contracts.md) · [cost engine](docs/specs/02-cost-engine.md) · [database](docs/specs/03-database.md) · [API](docs/specs/04-api.md) · [dashboard / UI](docs/specs/05-dashboard.md) · [Revit connector](docs/specs/06-connector.md) · [fake Revit](docs/specs/07-fake-revit.md) · [deploy](docs/specs/08-deploy.md) · [data governance](docs/specs/09-data-governance.md) · [data sources](docs/specs/10-data-sources.md) · [Rhino connector](docs/specs/11-rhino-connector.md)

---

## 3. AI models and tools used

| Tool / model | Role in the project |
|---|---|
| **Claude Code** (Claude desktop app, Code tab) | The engineering environment for the whole SDLC: reads and edits the repo, runs builds, tests, Docker, git and the browser |
| **Claude Opus 5.5**, lead agent | Planning, requirements, architecture and specs; reviewing and merging sub-agent work; security design |
| **Claude Opus 5.5**, parallel sub-agents | Built independent milestones at the same time against a shared contract: M3 fake Revit, M4 dashboard, M5 Revit connector; then M9–M13; the Azure→AWS swap; the dashboard redesign |
| **Claude Haiku 5.5**, web-fetch sub-agents | Cheap, fast web reading: the competitor Nezo's feature set; free public cost data sources (BLS PPI, NC State Construction Office awards) |
| **Claude Sonnet 5.5**, review sub-agent | An independent review of this submission against the course rubric, by a model that didn't write it |
| **Project skills** (`.claude/skills/`) and the `dataviz` skill | Reusable, versioned procedures the agent loads on demand: change the contract safely, add a migration, add a Revit category, Revit API patterns, run the stack; chart design rules |
| **Playwright MCP** and Claude's built-in browser | Checking the UI in a real browser; the app screenshots in this repo |
| **GitHub Actions** (not AI) | The independent judge: builds and tests every push, including the API against real Postgres |

How the work was split, and why: [docs/ai-workflow.md §1](docs/ai-workflow.md#1-tools-and-models-and-why-each).

---

## 4. AI engineering analysis


**What AI did particularly well**
- Turned a few sentences of intent into a use case study, an architecture with rejected alternatives and 11 specs detailed enough for **parallel agents to build without talking to each other**.
- Built the money math exactly: the engine passes every hand-worked example in spec 02 to the cent and prices 20,000 elements in under 50 ms.
- Went deep on security when asked: three layers of tenant isolation, each with a test.
- Stayed honest about limits: the connector was labeled "code complete, not yet run inside Revit" until it actually ran, and "SAMPLE" rates are labeled everywhere.

**Where AI struggled or failed**
- **Chose a stack before the requirements:** first a TypeScript/Node API, then C#/.NET, without tracing either to requirements. Asked why, it admitted: "I picked tools before laying out what the product requires, then switched halfway."
- **Made a vendor decision on its own:** deployed to **Azure** without being asked. I rejected it and it moved to AWS.
- **First UI redesign was busy and generic** ("very claude looking"). Rejected and redone.
- **Wrong audience for customer interviews:** suggested people from my career-fair and hackathon networks, none of whom work in construction.
- **"Done" when it wasn't:** **CI was red on `main` from 2026-11-04 until this submission** (GitHub Actions run 41779082010): two engine performance tests tuned on my laptop failed on GitHub's slower runners, while every local run was green. Found and fixed while preparing this submission. Separately, the redesign I asked for wasn't visible yet when I looked for it, because its agent was still running.

**Tradeoffs and challenges**
- **Speed vs. control:** five parallel agents built five milestones in one evening, but each merge needed review, and their work can't be seen until it's merged. Parallelism only worked because the contract and "done" criteria were written first.
- **Context vs. tokens:** a short CLAUDE.md that is always loaded, with long specs loaded only when a task needs them.
- **No Windows machine:** the fake Revit driver let the whole pipeline be built and tested on a Mac, but the add-in itself only ran in Revit at the very end, in a Parallels VM with Revit 2027. It worked with no code changes, but only the real run showed the slow first snapshot (54 s under ARM emulation) and the missing ribbon icons.
- **Model cost vs. quality:** Opus for decisions and code, Haiku for reading web pages.

**Prompting strategies**

| Worked | Didn't work |
|---|---|
| "Plan first… No app code yet": an explicit scope limit | Vague openers ("lets work on my architecture cost project") cost a round trip |
| Asking why ("why c# and/.NET like this is so random. find the best possible archiecture…"): made the AI justify choices | "i need to make sure i outdue what nezo is offering 10 fold" / "unstoppable": long, unfiltered feature lists |
| Hard rules in CLAUDE.md instead of repeating them in every prompt | Taking an agent's "done" without checking the commit, screenshots and CI |
| Specs with worked examples as the definition of done | |
| Asking for an audit instead of asking for features | |
| Short prompts that point at the plan ("ok do all the phases now", "ok keep going") once the plan was detailed | |

---

## 5. Engineering reflection

**Without AI.** I'm an architecture student, not a full-time developer. Without AI I would have built a much smaller tool: probably a pyRevit script that exports schedules to a spreadsheet with fixed rates, over the whole semester. The live pipeline (connector → SignalR → engine → dashboard), multi-tenant security with row-level security, PDF/Excel exports and AWS infrastructure as code would each have been a project of their own. I would also have spent most of my time on syntax and setup instead of on the decisions that matter for the product.

**What AI helped me do better.** It let me work like an engineering lead: define the product, write the requirements and constraints, make the architecture decisions, and review the work, while agents did the typing in parallel. It also raised things I wouldn't have known to ask about at the start: SignalR backplanes, Postgres RLS, versioned contracts for add-ins already installed in offices, licensing of PDF and Excel libraries.

**What AI made harder or potentially worse.**
- It makes confident choices that look reasonable (Node, Azure, a busy UI) unless you ask "why?". The defaults aren't neutral.
- It's easy to accept "done" too early: the red CI went unnoticed for a month because each local run was green.
- Volume: 45+ commits and about 2,800 lines of specs are a lot to review honestly. I relied on tests and on the hard rules to stay in control.
- One vendor: every model I used is a Claude model (Opus, Sonnet, Haiku). I chose them per task and used a different one for review, but a model from another vendor would be a more independent check. Next time I'd add one for review.
- Code I didn't type is code I understand less. The Revit connector compiled and passed its unit tests for weeks before it ever ran in Revit. When it finally did, it worked, but the problems it showed (a slow first snapshot, missing icons) are ones I now have to debug myself.

**What I learned about engineering software with AI.**
1. **The spec is the product.** The quality of the code followed the quality of the plan, the specs and CLAUDE.md, not the quality of any single prompt.
2. **Ask "why" before "build".** The most valuable prompts were challenges, not instructions.
3. **Write down what "correct" means before the AI writes code** (worked examples, acceptance criteria, security tests). Otherwise the AI grades its own work.
4. **Verify outside the agent:** CI, a browser, a different model. Local green isn't done.
5. **Match the model to the job:** strong models for decisions, cheap ones for reading, and a different one for review.

---

## 6. Supporting documentation and context files

**Context files given to the AI**

| File | What it is |
|---|---|
| [CLAUDE.md](CLAUDE.md) | Always-loaded instructions for the coding agent: architecture, which spec to read for which task, 10 hard rules, session protocol |
| [.claude/skills/](.claude/skills) | Project skills: `change-contracts`, `ef-migration`, `add-cost-category`, `revit-api-patterns`, `run-stack` |
| [docs/PLAN.md](docs/PLAN.md) | Build plan: milestones M0–M19 and the Version 4 roadmap to market (P1–P5), with tasks, specs to read and "done when" criteria |
| [docs/specs/](docs/specs) | 11 specs, the source of truth the agents build against |
| [.editorconfig](.editorconfig), [Directory.Build.props](Directory.Build.props) | Code style and build rules enforced on every build (nullable, warnings as errors) |

**Engineering documents**

| File | Contents |
|---|---|
| [docs/user-guide.md](docs/user-guide.md) | How to use CostLive: start a project, connect Rhino or Revit, design live, compare structural systems, price, report, share, troubleshoot |
| [docs/architecture.md](docs/architecture.md) | System architecture, requirements → decisions with rejected alternatives, scaling, risks |
| [docs/security.md](docs/security.md) | Threat model, authentication, tenant isolation, the tests that prove it, known gaps |
| [docs/requirements.md](docs/requirements.md) | Scope, constraints, assumptions, functional and non-functional requirements, user stories |
| [docs/use-cases.md](docs/use-cases.md) | Problem, personas, workflows, UC1–UC9 with acceptance criteria, success measures |
| [docs/testing.md](docs/testing.md) | Test strategy, suites and counts, results, bugs found, what isn't covered |
| [docs/ai-workflow.md](docs/ai-workflow.md) | Tools and models, SDLC map, iterations, AI successes and failures, prompting strategies |
| [docs/ai-workflow/prompt-log.md](docs/ai-workflow/prompt-log.md) | The prompts, verbatim with timestamps, phase and technique tags, notes, the AI's reply and full sub-agent briefs |
| [docs/demo-script.md](docs/demo-script.md) | The 60-second demo |
| [docs/deploy-aws.md](docs/deploy-aws.md) | AWS deployment runbook |

**Screenshots** ([`/screenshots`](screenshots)): `prompts/` holds every AI session, including planning; `app/` holds the finished application. See [screenshots/README.md](screenshots/README.md).

---

## Status and known limitations

| Part | State |
|---|---|
| Cost engine, API, live updates, database | Working, tested |
| Accounts, roles, tenancy (RLS), device tokens, contractor share links | Working, tested with dev sign-in; OIDC not yet run against a real identity provider |
| Dashboard | Working, verified in the browser, including New project and Structure |
| Fake Revit model | Working |
| Revit connector | Run live in Revit 2027.4 in a Parallels VM (2026-12-06): Snowdon Towers priced ($23.89M, 5,589 elements), budget alert, delete and undo back to the exact total. First snapshot is slow (54 s under ARM emulation); the rest of the spec 06 checklist isn't run yet |
| Rhino connector | Run live in Rhino 8.22 on the Mac (2026-12-06): connect, edit-to-estimate in 283 ms, select and heatmap from the dashboard; not yet run on Windows |
| Docker packaging, AWS infrastructure as code | Working locally; not yet deployed |

- **Sample cost data.** Rates are illustrative and labeled SAMPLE; firms bring their own rates (Excel import).
- **Revit 2025, 2026 and 2027 only.** Linked models are not included.
- **One API instance** holds live state; the Redis backplane for scaling out exists but hasn't run in production.
