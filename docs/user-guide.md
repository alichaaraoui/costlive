# CostLive user guide

How to run a project with CostLive from the first sketch to a priced design: start a project, connect your model in Rhino or Revit, design with the cost in view, and use the numbers to make decisions such as steel versus mass timber.

The specs under [`docs/specs`](specs) are the engineering reference. This guide is for the architect using the tool.

## Contents

1. [What CostLive does](#1-what-costlive-does)
2. [Before you start](#2-before-you-start)
3. [Start a project](#3-start-a-project)
4. [Connect your model](#4-connect-your-model)
5. [Design with the cost in view](#5-design-with-the-cost-in-view)
6. [Make decisions](#6-make-decisions)
7. [Price everything in the model](#7-price-everything-in-the-model)
8. [Report and share](#8-report-and-share)
9. [Project settings](#9-project-settings)
10. [Troubleshooting](#10-troubleshooting)
11. [Limits](#11-limits)

---

## 1. What CostLive does

CostLive reads your Rhino or Revit model while you work and prices it. Every element (walls, floors, roofs, structure, windows, doors, rooms) gets a quantity and a unit rate. The total, the $/SF and the breakdown update within about a second of each edit, in the browser and in a panel docked inside Rhino or Revit.

Only quantities, type names and a few parameters leave your computer. Geometry never does.

![A live estimate from Revit: total, likely range, budget and cost by division](screenshots/revit-overview.png)

## 2. Before you start

**Run CostLive.** On the machine that hosts it (for the course, your Mac):

```bash
docker compose up -d --build
```

Open http://localhost:8080. In local development, sign in with **Demo User** (owner) or **Avery Architect** under *Dev sign-in*; there is no password. To look around without a model, open http://localhost:8080/?demo=1.

**Roles.** Owners manage the team. Architects create projects, device tokens and share links. Viewers only read. A contractor you share with needs no account (§8).

## 3. Start a project

From the project list choose **New project** (it's also under the project name in the top bar).

![New project form](screenshots/new-project.png)

| Field | What it does |
|---|---|
| **Project name** | Shown everywhere, including reports |
| **Building type** | Office, residential, education… Used for benchmarks |
| **Design stage** | Concept, Schematic design, Design development or Construction documents. Sets how wide the *likely range* around the total is: wide at Concept, narrow at CDs |
| **Location** | A location factor that scales every rate (San Francisco 1.28, Charlotte 0.92…) |
| **Cost library** | The rates that price the model. The sample library is illustrative (§11); import your own in Library (§7) |
| **Budget** | Optional. Turns on the budget bar and the over-budget alert |
| **Modelling in** | Rhino or Revit. Only changes the connect steps you see next |

**Create project** makes the project and a **device token** for it, then shows one screen with:

- a ready-made `connector.json` (server address, project id and the token). Copy it now: the token is shown once, and CostLive keeps only a hash of it;
- the connect steps for Rhino or Revit, which are the same as §4.

Only architects and owners can make device tokens. A viewer who creates a project gets the steps without a token and asks an architect for one.

> The address in `connector.json` is the one your browser uses. If the connector runs on another machine or in a VM, change `serverUrl` and `dashboardUrl` to an address that machine can reach (for Parallels: `http://10.211.55.2:5080` and `:8080`).

## 4. Connect your model

Both connectors read the same settings file:

| OS | File |
|---|---|
| macOS (Rhino) | `~/Library/Application Support/CostLive/connector.json` |
| Windows (Rhino or Revit) | `%AppData%\CostLive\connector.json` |

One file means one project per computer at a time. To switch projects, replace `projectId` and `deviceToken`, or reconnect from a second device token.

### 4.1 Rhino 8 (Mac or Windows)

**Install.** On the Mac: `tools/package-rhino.sh --install`, then restart Rhino. The commands start with `CostLive`.

**Name your layers by what they are.** CostLive classifies each object by its deepest layer name. The leaf is the type and the parent path is the family, so put the material or system in the name:

| Layer | Priced as |
|---|---|
| `Wall::Exterior Brick`, `Wall::Interior Partition`, `Wall::Wood Stud::Exterior Board and Batten` | Walls, by area. `Exterior`/`Interior` (or `Ext`/`Int`) in a name sets the wall's function |
| `Floor::Slab on Grade`, `Floor::Concrete Deck`, `Floor::Wood Framed::I-Joist Subfloor` | Floors, by area |
| `Roof::TPO Membrane`, `Roof::Wood Framed::Standing Seam Metal` | Roofs, by area |
| `Structure::Steel::Column`, `Structure::Steel::Beam`, `Structure::Wood::Beam` | Columns and beams, by length |
| `Curtain Wall::Glazing`, `Window`, `Door`, `Stair`, `Railing`, `Ceiling::Acoustic`, `Foundation::Footings` | Their own categories |
| Blocks named `Window - Clad Wood Casement 3x6`, `Door - Sliding Glass 12x8` | Counted, priced each |

Two sample models follow these rules: a 4-storey steel office (`tools/rhino/sample_office.py`) and a wood frame farmhouse (`tools/rhino/sample_farmhouse.py`).

**Or start with a massing box.** Put a closed solid on a `Mass` layer. CostLive derives floors at 13 ft floor to floor, a facade with 40% glazing, and a roof, all priced at the Concept stage. Change these with object or layer user text: `costlive.floorToFloorFt`, `costlive.glazingRatio`.

**Optional user text** (object wins over layer): `costlive.level` (for example `Level 2`), `costlive.function` (`Exterior` / `Interior`), `costlive.category` and `costlive.type` to force a classification.

**Connect.** Run `CostLiveConnect` in the open document, or press Connect in the CostLive panel (`CostLivePanel`). The first snapshot prices every object. After that each edit updates the estimate; on the Mac an edit reached the dashboard in under 300 ms.

| Command | Does |
|---|---|
| `CostLiveConnect` / `CostLiveDisconnect` | Start or stop streaming this document |
| `CostLiveResync` | Send a full snapshot again |
| `CostLivePanel` | The docked dashboard |
| `CostLiveClassify` | Select objects, pick a category and type; writes the user text for you |

### 4.2 Revit 2025, 2026 or 2027 (Windows)

**Install** (close Revit first):

```powershell
powershell -ExecutionPolicy Bypass -File tools\install-connector.ps1 -RevitVersion 2027
```

Use `2025`, `2026` or `2027`. On a Windows VM without the .NET SDK, build on the Mac and install that build:

```bash
dotnet build src/CostLive.Connector.Revit -c Release -p:RevitVersion=2027 -o artifacts/revit2027
```

```powershell
powershell -ExecutionPolicy Bypass -File \\Mac\Home\Downloads\revit-cost-live\tools\install-connector.ps1 -RevitVersion 2027 -BuildOutput \\Mac\Home\Downloads\revit-cost-live\artifacts\revit2027
```

**Connect.** Open the model, then **CostLive › Connect** on the ribbon. A **CostLive** pane docks on the right with the same dashboard. Walls, floors, roofs, structure, doors, windows, curtain walls, stairs, railings and rooms are read with their type and family names, compound layers and room finishes. Revit design options are priced separately (§6.2).

![Snowdon Towers priced live in Revit 2027](screenshots/revit2027-live.jpg)

The first live run, Autodesk's Snowdon Towers sample in Revit 2027: 5,589 elements, $23.89M, the over-budget alert, and a deleted door priced at −$2,355 then restored to the exact total by Undo. Details in [spec 06 §11.1](specs/06-connector.md).

## 5. Design with the cost in view

| Screen | Use it to |
|---|---|
| **Overview** | Watch the total, the likely range for the stage, the change since the last edit, $/SF, the share of the model that is priced, and the budget bar |
| **Breakdown** | See every line by UniFormat division: quantity × unit rate = total, with its source (type, assembly layer, room finish or allowance). *Top drivers* lists the five biggest lines. Turn on *Carbon* for embodied carbon per line |
| **Changes** | See each edit with its cost delta, and the total over time against the budget |

**Find the expensive parts in the model.** *Color model in Rhino/Revit* (Overview) colors the view by cost in five bands. Click a line or top driver and its elements are selected in the model.

**Budget alerts.** When an edit crosses the budget, or comes within the *near* band (3% by default), an alert appears in the dashboard and in the docked pane at once.

## 6. Make decisions

### 6.1 Which structure: steel, mass timber, concrete or wood?

**Structure** prices the same building with four structural systems, side by side.

![Structure comparison for the sample office](screenshots/structure-office.png)

How it works, in plain terms:

1. CostLive takes what your model spends on structure: columns, beams and upper floors (UniFormat B10). The ground slab isn't included.
2. It works out the floor area that structure carries, and finds which system your model looks like (steel members, concrete slabs, joists, glulam or CLT).
3. Each system replaces that structure with its own cost per square foot over the same area, and scales the footings: about 15% smaller for mass timber, 20% smaller for wood frame, 15% larger for concrete.
4. Everything else (envelope, roof, interiors, services, markups) stays as modelled, so the difference is the structure decision alone.
5. The rates are **anchored to your model**. The system your model already uses costs exactly what your model says, and the others move by how much more or less they cost per square foot. If nothing matches, the sample rates stand.

Each column shows the total, $/SF, the difference from your model, the structure and footing costs, embodied carbon, and notes on floor depth, spans, fire protection and schedule. A **Check:** line appears when the building is taller than a system usually allows (light wood frame above about 5 storeys, mass timber above about 18). *Cost and carbon side by side* puts both on one chart.

For the sample office (steel, 4 levels, $7.65M):

| System | Total | vs model | Carbon |
|---|---|---|---|
| Light wood frame | $6.62M | −$1.03M | 369 t |
| Concrete flat plate | $7.48M | −$167k | 782 t |
| Steel frame, composite deck (model) | $7.65M | 0 | 602 t |
| Mass timber, CLT on glulam | $7.91M | +$259k | 458 t |

So for this office, mass timber costs about 3% more than steel and saves about 140 t of carbon. Concrete is a little cheaper and has the most carbon. Wood frame is cheapest, but check its height limit and spans for an office.

The system rates and carbon factors are **SAMPLE** figures for early decisions, not a quote ([spec 02 §18](specs/02-cost-engine.md)).

### 6.2 Design options (Revit)

Model alternatives as Revit design options (*Manage › Design Options*). **Options** prices every option against the primary: a one-line answer (`Metal panel instead of brick veneer: −$184k`), each option's total, and which divisions the difference comes from.

### 6.3 Against the budget and over time

Freeze a **milestone** at each stage (Reports, §8) and compare later versions against it by division and line.

## 7. Price everything in the model

**Coverage.** The Overview says how much of the model is priced (`91.0% priced · 44 types unpriced`). Unpriced elements are left out of the total, so clear them before trusting the number.

**Library › Mapping** lists each unpriced type (in Rhino: each unclassified layer) with suggested cost items and how confident each match is. **Accept** a suggestion, or *Choose a different item…*. The rule applies to every element of that type, now and later, and the model re-prices live.

**Library › Rates** shows the library the project uses. *Import your rates* takes an Excel sheet (download the *Template*), shows what changes before you save, and saves a new library version. Projects stay on their version until you *Upgrade*.

## 8. Report and share

**Reports.** *Print summary* prints a one-page estimate. *Exports* downloads PDF or Excel for the current estimate or any milestone; the numbers match the dashboard to the cent. *Freeze current* saves a milestone (Concept, SD, DD, CD or a name), which you can later compare with another milestone or with now.

**Share with a contractor.** *Settings › Share links* makes a link (with an expiry, and whether they may comment or propose rates). The contractor opens it with no account, sees the estimate, and can comment or propose a rate. You review the proposals in **Review** and accept or reject each.

## 9. Project settings

*Settings › Estimate*: budget and its near band, design stage, escalation to the construction midpoint (or a fixed escalation markup), location factor, gross floor area override, and markups (general conditions, overhead and profit, contingency, escalation; rename, reorder, add, remove). Saving re-prices the model live.

*Settings › Team* (owners): invite people with a role. *Settings › Devices* (architects): make or revoke connector tokens. *Settings › Share links*: see §8.

## 10. Troubleshooting

| Symptom | Fix |
|---|---|
| The pane says *Waiting for Revit/Rhino* | Press Connect (Revit ribbon or `CostLiveConnect`) with the model open |
| *CostLive refused this connector's device token* | The token is wrong or revoked. Make a new one in *Settings › Devices* and paste it into `connector.json` |
| The connector can't reach the server | `serverUrl` must be reachable from that machine. From Parallels use the Mac's address (`http://10.211.55.2:5080`), not `localhost` |
| The pane shows a sign-in page | Sign in once in the pane; it keeps the session |
| Many types unpriced | Library › Mapping (§7). In Rhino, rename layers as in §4.1 or use `CostLiveClassify` |
| Revit shows *Not Responding* after Connect | The first snapshot reads the whole model in one pass. Snowdon Towers took 54 s in a Windows-on-ARM VM; wait for the status bar to say it connected |
| The estimate doesn't change | Check the connection dot in the top bar; `CostLiveResync` (Rhino) or *Resync* (Revit) sends the model again |
| Logs | Revit: `%AppData%\CostLive\logs`. Rhino: warnings on the command line, everything in `connector-rhino.log` next to `connector.json` |

## 11. Limits

- **Sample cost data.** Rates, system rates and carbon factors are illustrative and labeled SAMPLE. Import your firm's rates for real estimates.
- **Revit 2025, 2026 and 2027** on Windows; linked models aren't read. **Rhino 8** on Mac (tested live) and Windows (not yet tested).
- **One project per computer** at a time (one `connector.json`).
- The structure comparison prices systems per square foot of floor. It isn't a structural design: check spans, grids and code with your engineer.
