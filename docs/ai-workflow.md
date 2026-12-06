# AI-assisted workflow

How CostLive was built with AI, with evidence. The prompts are in the [prompt log](ai-workflow/prompt-log.md) (exported from the Claude Code session logs, verbatim, with timestamps) and rendered as screenshots in [`/screenshots/prompts`](../screenshots/prompts). Section numbers like "S01" below refer to sessions in that log.

## 1. Tools and models, and why each

| Tool / model | Role | Why this one for this job |
|---|---|---|
| **Claude Code** (desktop app, Code tab) | The engineering environment: reads and edits the repo, runs builds, tests, Docker and git | Works on the real repo with real feedback (compiler, tests, browser) instead of pasting code into a chat |
| **Claude Opus 5.5** (lead agent) | Planning, requirements, architecture, specs, code review of sub-agent work, integration and merges | The hardest reasoning: trade-offs between stacks, money math, security design. Errors here are expensive |
| **Claude Opus 5.5 sub-agents** (general-purpose, one per milestone, parallel) | Built milestones in parallel: M3 fake Revit, M4 dashboard, M5 connector (S01); M9, M10, M11, M12, M13 (S02); the Azure→AWS swap and the calmer redesign (S02) | Milestones were designed to be independent (their own projects, a shared contract), so they could run at the same time. Each got a narrow brief: its spec, its files, its done criteria |
| **Claude Haiku 5.5** (web-fetch sub-agents) | Reading web pages: Nezo's feature set (competitor), free public cost data sources (BLS PPI, NC SCO awards) | Reading and summarizing pages is cheap work; a small, fast model is enough. Its findings went into PLAN.md v3 (competitor position) and spec 10 (data sources, with their URLs) |
| **Claude Sonnet 5.5** (review sub-agent, S07) | Independent review of this submission against the course rubric | A different model reviewing the work avoids the author grading itself; see §7 |
| **Project skills** (`.claude/skills/`) | Reusable procedures the agent loads on demand: `change-contracts`, `ef-migration`, `add-cost-category`, `revit-api-patterns`, `run-stack`; plus the general `dataviz` skill for charts | Encodes a multi-file procedure once (for example a contract change touches C#, TypeScript, the version and spec 01 in one commit), so no session gets it half right |
| **Playwright MCP + Claude's built-in browser** | Verifying the dashboard in a real browser and taking the app screenshots | "The tests pass" is not "the screen is right"; UI work was checked visually (M4, M13) |
| **GitHub Actions** (not AI) | The independent judge: builds and tests every push | Catches what an agent's local run doesn't (it caught the flaky performance tests, §5) |

**Model selection rule used:** Opus for decisions and anything touching money, security or architecture; Opus sub-agents for building against a written spec; Haiku for reading and summarizing web pages; a different model (Sonnet) for review.

## 2. The SDLC, and where AI was used in each phase

| Phase | What was produced | How AI was directed | Evidence |
|---|---|---|---|
| 1. Planning | [PLAN.md](PLAN.md): milestones M0–M19, each with tasks, the specs to read, and "done when" criteria; dependency order for parallel work | Stopped the AI from coding and asked for a plan first (§3, iteration 1) | S01 02:18–02:24; S02 23:27 (audit and v2 plan); S05 (v3 plan) |
| 2. Requirements | [use-cases.md](use-cases.md) (problem, 4 personas, UC1–UC9 with acceptance criteria, success measures); [requirements.md](requirements.md) (FR, NFR, user stories) | Asked for a use case study before a prototype | S01 02:02 |
| 3. System and UI design | [architecture.md](architecture.md) (requirements → decisions table with rejected options), specs 01–11, [spec 05](specs/05-dashboard.md) (dashboard design system) | Challenged the AI's stack twice until each choice traced to a requirement; rejected the first UI | S01 02:09, 02:11; S02 04:44 |
| 4. Implementation | 45+ commits, one per milestone task; parallel sub-agents; [CLAUDE.md](../CLAUDE.md) as the always-loaded context | Context engineering (CLAUDE.md + specs + skills); one milestone at a time; agents in parallel only where milestones were independent | git log; S01 03:06; S02 23:35 |
| 5. Testing | 288 local tests + 93 API tests; CI; manual live-loop and browser checks | Tests written from the spec's worked examples, not from the code | [testing.md](testing.md) |
| 6. Documentation | README, specs, architecture, security, testing, this file | Docs updated in the same commit as the code (session protocol step 4) | git log |

## 3. Iterations: how the prompts and the product improved

**Iteration 1: from "just build it" to plan → spec → build (S01).**
The first prompts were vague ("ok i wannt to build my cost in revot and arhitectural cost estimation app", "lets build a plan"). The AI offered a reasonable but wrong-scoped plan: a web app fed by exported schedules. I redirected it to the actual product ("a full Revit Plugin… allowing you to see live the cost"), then to a separate application that integrates with Revit live. When it was about to start scaffolding, I **interrupted the tool call** and asked: *"shoudl we make a detailed build plan first, a spec file and maybe some skills… to use the least tokens, highest output"*. The final instruction was precise: *"Yes, write the build plan, use cases, architecture, specs and project skills into ~/revit-cost-live. No app code yet."* That set the pattern for the whole project: write the spec, then build against it.

**Iteration 2: challenging the stack until it traced to requirements (S01).**
The AI first proposed a TypeScript/Node API. I asked *"y why is gthe backend typescript node??? why dont we actualy buld a real backend databse?"* It answered, correctly, that Postgres was already the database and Node only the API layer, then switched to C#. I pushed again: *"why c# and/.NET like this is so random. find the best possible archiecture we could use for this. even why a react front end?"* The AI admitted: *"I picked tools before laying out what the product requires, then switched halfway."* It then started from requirements (R1 "must run inside Revit → .NET", R2 "< 1 s", R3 "exact money math"), and every choice in [architecture.md](architecture.md) now has a "Rejected" column and a "Why". The key decision, one pure C# engine shared by the server and the connector, came out of this push-back.

**Iteration 3: context engineering so each session starts right (S01 → all).**
[CLAUDE.md](../CLAUDE.md) is under 100 lines and loaded in every session: a one-screen architecture, a "read only the specs this task needs" table, 10 hard rules (money is `decimal`, geometry never leaves the model, Revit API calls only on Revit's thread, the engine is pure…), and a 5-step session protocol. Detail lives in the specs, which are loaded only when needed, to save tokens and keep the agent focused. When a local toolchain bug appeared (x64 .NET 10 in the arm64 folder), the workaround went into CLAUDE.md so no later session lost time rediscovering it.

**Iteration 4: parallel agents (loop engineering) (S01, S02).**
I asked *"cant you deploy deifferent agents to work on diff tasks at once?"* The plan already had a dependency order, so M3 (fake Revit), M4 (dashboard) and M5 (connector) ran as three sub-agents against the shared contract (spec 01), each in its own branch, merged by the lead agent after review. In S02 the audit ("give me an audit and a plan on how strongg we can build tha to be") became v2 milestones M8–M13, and five agents built M9–M13 in parallel. The loop for each was the same: read the spec, build, test, tick the PLAN checkbox, commit with the milestone name.

**Iteration 5: UI rejected and redesigned (S02).**
M13's first dashboard passed its tests, but I rejected it: *"i must say the ui is very overwelming for the eye. and it is very claude looking."* The AI saved the old design under a git tag (`ui-v2-drawing-sheet`) and ran a "calmer dashboard" agent; spec 05 was rewritten as a quiet design system ("one number first"). Screenshots of the result are in `/screenshots/app`.

**Iteration 6: v3 grounded in the market before features (S05).**
I asked for RAG, an ML layer and Spark ideas from another course project, then required security guardrails ("is data being shared and trained on"), then a market test ("tool wise, buisness wise, startup wise, compeittor wise, how does this perform. whats good, not goood, not needed, missing"). The result in [PLAN.md](PLAN.md) v3: spec 09 (data governance) written **before** any ML code, "the engine owns every number" (LLMs never produce a figure), Spark deferred until data volume needs it, and a scorecard every milestone must move.

## 4. Where AI did well

- **Turning intent into structure.** From a few sentences it produced a use case study with acceptance criteria, an architecture with rejected alternatives, and 8 specs (11 by v3) detailed enough for parallel agents to build against without talking to each other.
- **Parallel implementation against a contract.** Three, then five agents building separate milestones merged cleanly because the message contract (spec 01) and the "done when" criteria were fixed first.
- **Exact, testable money math.** The engine passes every hand-worked example in spec 02 to the cent, and stays within its performance targets (20,000 elements priced in under 50 ms on the laptop).
- **Security depth when asked.** Tenancy got three layers (route helper, hub filter, Postgres RLS), each with a test.
- **Honest about limits.** It labeled the connector "code complete, not yet run inside Revit" everywhere instead of claiming it worked, until it ran in Revit 2027 at the end of the project, and labeled sample rates SAMPLE.
- **Research with sources.** The Haiku agents read Nezo's own site and the public data sources' pages, so the competitor analysis and spec 10 come from those pages, not from the model's memory.

## 5. Where AI failed, misled or needed correcting

| What happened | Why it mattered | What I did |
|---|---|---|
| Chose a TypeScript/Node backend, then C#/.NET, without first laying out the requirements (S01 02:09–02:11) | A stack that doesn't follow from requirements gets rewritten later | Challenged it twice; required every choice to trace to a requirement with alternatives rejected |
| Started scaffolding code before there was a plan (S01 02:18) | Code without a spec drifts and wastes tokens | Interrupted the tool call; plan, specs and skills first, "No app code yet" |
| Picked **Azure** for deployment on its own (M12, S02) | A vendor choice the owner never made | *"what is it doing with microsoft?… i dont want to use AZURE"*. Azure was removed; AWS (ECS Fargate + RDS, CDK) replaced it, and Azure is listed in architecture.md as rejected for owner preference |
| First dashboard redesign was busy and looked generic, "very claude looking" (S02 04:44) | Architects need one calm number inside a small Revit panel | Rejected it; kept the old version as a git tag; asked for a quieter design; spec 05 was rewritten |
| Suggested customer-interview contacts from my career fair and hackathon networks, none of whom work in construction (S05 13:34–13:35) | Wrong audience gives useless validation | Rejected it bluntly ("none of these people work on consutrction"). It admitted it "overreached" and switched to cold outreach to estimators, preconstruction managers and BIM managers |
| The redesign wasn't visible when I looked for it (S02 05:11 "where is the redesign>"): the agent was still running in its own copy of the code | Background agents' work can't be seen until it's merged | Checked the commit and screenshots before accepting the new design |
| A dashboard test was flaky (it asserted before the live data arrived) | Red CI erodes trust in every test | Fixed to wait for the project name and live status (commit `a67fe96`) |
| **CI was red on `main` from 2026-11-04 until this submission** (GitHub Actions run 41779082010): two engine performance tests passed on the laptop (Release) but failed on GitHub's 2-vCPU runner (56 ms and 76 ms against a 50 ms target) | The AI wrote wall-clock thresholds tuned to my machine and called the milestone done from local runs | Found while preparing this submission (S07). Kept the spec's target for laptops; CI gets 3× headroom via `CI=true`; documented in spec 02 §9. Lesson: "done" means green in CI, not green locally |
| Local toolchain: an x64 .NET 10 SDK in the arm64 folder crashed ASP.NET Core (`BadImageFormatException`) | The agent could have kept retrying | Diagnosed once; workaround (run the API and its tests in Docker) recorded in CLAUDE.md for every later session |
| Repeated API/network errors at the very start of S01 ("Try again" ×3) | Tool reliability is a real constraint | Retried; no work lost because nothing had been written yet |

## 6. Prompting strategies

**Worked:**
- **Plan first, then "No app code yet."** An explicit scope limit in the prompt stops the agent from doing more than asked.
- **Asking why** ("why c# and/.NET like this is so random…"). Asking for the reasoning behind a choice exposed that the first stack wasn't reasoned at all.
- **Rules in context, not in each prompt.** Hard rules in CLAUDE.md (money is `decimal`, no geometry leaves the model, no licensed data) were followed across 45+ commits without repeating them.
- **Specs with worked examples as the definition of done.** Agents could build in parallel because "correct" was written down in advance.
- **Milestone-sized prompts** ("ok do all the phases now", "ok keep going", "ok go do this"): short prompts work once the plan they point to is detailed.
- **Asking for an audit** ("give me an audit and a plan on how strongg we can build tha to be") produced v2 more reliably than asking for features.
- **Naming constraints and values directly:** "i dont want to use AZURE", "security guardrails of course are a big thing to, is data being shared and trained on and such".

**Didn't work, or worked badly:**
- **Vague openers** ("lets work on my architecture cost project") cost a round trip each time; the AI had to ask or guess.
- **Pushing for scale without a filter** ("i need to make sure i outdue what nezo is offering 10 fold", "unstoppable") produced long feature lists. Asking it to test against the market was what cut them down.
- **Trusting an agent's "done"** without checking the commit, screenshots and CI (the redesign status, the red CI).
- **Typos and fragments** mostly worked (the model recovered intent), but cost precision on details like file locations.

## 7. Session 07: preparing this submission (2026-12-06)

Prompts: "COST LIVE IS DUE TODAY", then the course's final-project brief, pasted in full while the agent was already looking for the project (both are in the prompt log, session 07). What the AI did, and what I checked:

1. Exported the prompts from the CostLive sessions out of Claude Code's own session logs into [prompt-log.md](ai-workflow/prompt-log.md) and rendered them as screenshots, rather than reconstructing them from memory.
2. Ran the full stack in Docker and the fake Revit model against it, then captured the app screenshots with Playwright.
3. Ran every local test suite (288 passing). Checked CI and found it red on `main`; fixed the cause (§5) rather than hiding it.
4. Wrote the missing documents: [requirements.md](requirements.md), [security.md](security.md), [testing.md](testing.md), this file, and the README in the rubric's structure.
5. A Sonnet sub-agent reviewed the README and docs against the rubric independently; its findings and what was changed are in [ai-workflow/rubric-review.md](ai-workflow/rubric-review.md).
