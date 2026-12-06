# 60-second demo

The story in one line: **"Watch the cost of this building change while I design it."**

Two versions: the **Mac demo** uses the fake Revit model and works today; the **Revit demo** is the same story in real Revit once the connector has been tested on Windows.

## Setup (before recording)

```bash
docker compose up -d --build                      # db + api + dashboard on http://localhost:8080
```

- Reset to a clean model so the numbers match this script: `docker compose down -v && docker compose up -d --build` (deletes local data).
- Browser at `http://localhost:8080/projects/00000000-0000-0000-0000-00000000b001`, window about 1440×900, dark mode.
- Mac demo: a terminal beside the browser, font large enough to read.
- Revit demo: Revit on the left (Snowdon Towers open, CostLive pane docked right), browser on the right.

## Mac demo (fake Revit model)

| Time | Do | Say |
|---|---|---|
| 0:00 | Dashboard open, empty state ("Open your model in Revit and click Connect") | "Architects get cost feedback weeks after they design. CostLive gives it to them while they design." |
| 0:05 | Run `dotnet run --project tools/CostLive.FakeRevit -- --server http://localhost:8080 --interval 5` | "Here's a 4-story mixed-use building connecting from Revit." |
| 0:08 | Total appears: **$9.90M, $225/SF**, under the $10.5M budget | "Every wall, slab, door and column priced instantly: $9.9 million, $225 a square foot." |
| 0:18 | Step 2 lands: curtain wall facade, **+$79k** | "Swap one facade to curtain wall: eighty thousand dollars, the moment it's drawn." |
| 0:33 | Step 5 lands: Level 5 added, **+$2.42M**, budget bar turns red, **over budget** | "Add a floor and you're $1.9 million over budget. You know now, not in three weeks." |
| 0:38 | Step 6: Level 5 removed, total back exactly | "Take it back out, and it's exact to the cent." |
| 0:42 | Click the top cost driver, show the terminal printing `SELECT 3 elements` | "Click any cost driver and those elements are selected in Revit." |
| 0:47 | Unpriced panel: assign **SIP Panel 6in → gypsum partition** | "Anything we can't price is flagged, and one click maps it. The rule is remembered." |
| 0:54 | Scroll to the cost timeline | "Every change is tracked, so you can see how the design moved the budget." |
| 0:58 | End on the hero row | "CostLive: see what your building costs while you design it." |

## Rhino demo (Mac, Rhino 8)

Setup: `tools/package-rhino.sh --install`, restart Rhino, put the project id and a device token in `~/Library/Application Support/CostLive/connector.json` (spec 11 §12). Open `artifacts/rhino/r1-mass-test.3dm` or draw a box on a layer named `Massing`.

| Time | Do | Say |
|---|---|---|
| 0:00 | A 100 × 60 × 39 ft box on the `Massing` layer, CostLive panel open | "Before there's a Revit model, there's a massing study. The client already asks what it costs." |
| 0:05 | Panel → **Connect** | "One click: the box becomes three floors, a facade, glazing and a roof." |
| 0:08 | Total appears: **$3.50M, $194/SF**, range **$2.80M – $4.55M · Concept** | "A concept-stage number with an honest range, because a box isn't a building yet." |
| 0:15 | Gumball the top face up to 52 ft | "Add a floor and the estimate follows: 24,000 square feet, plus $1.1 million." |
| 0:22 | Back to 39 ft | "Take it back and it's exact to the dollar." |
| 0:28 | Dashboard → **Color model in Rhino** | "The expensive parts light up in the viewport. The file itself isn't touched." |
| 0:35 | Breakdown → select the roof line | "Click any line and Rhino selects what it came from." |

## Revit demo (once the connector is verified on Windows)

Same beats, real actions in Revit instead of script steps: open Snowdon Towers → Connect → total appears; change a wall type to curtain wall; copy a level up; delete it; click a driver to select in Revit; map an unpriced type in the docked pane.

## What not to say

- Don't present the sample rates as real prices. The SAMPLE badge is on screen; say "sample rates; firms plug in their own."
- Don't claim accuracy numbers yet. Accuracy is measured in pilots (use-cases.md, success measures).
