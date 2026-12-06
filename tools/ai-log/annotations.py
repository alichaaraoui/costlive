"""Annotations for the prompt log: SDLC phase, prompt technique and what each prompt led to.

Written on 2026-12-06 from the session record. Annotations explain the prompts; they never change them.
The prompts themselves are exported verbatim from the Claude Code session logs.
"""

PHASES = ["Planning", "Requirements", "Design", "Implementation", "Testing", "Operations", "Documentation"]

# id -> (phase, technique, note)
# technique: what the prompt does as an engineering move (Scope, Redirect, Challenge, Constraint,
# Gate, Delegate, Verify, Correct, Research, Context, Retry, Status, Run)
ANN = {
    "S01-P01": ("Planning", "Scope", "Opening idea, stated loosely. The AI could only guess the scope, so it asked questions; a sharper opener would have saved this round trip."),
    "S01-P02": ("Operations", "Retry", "The API was unreachable (network error); the prompt was resent."),
    "S01-P03": ("Operations", "Retry", "Same network error."),
    "S01-P04": ("Operations", "Retry", "Same network error; the next attempt went through."),
    "S01-P05": ("Planning", "Scope", "Asked for a plan before any code. The AI proposed a web app fed by exported Revit schedules."),
    "S01-P06": ("Requirements", "Redirect", "Rejected the export-based plan and named the real requirement: live cost inside the model. This became UC1/UC2."),
    "S01-P07": ("Design", "Redirect", "Moved the cost software out of Revit into its own app with a thin connector. This is the core architecture decision (connector → server → dashboard)."),
    "S01-P08": ("Planning", "Constraint", "Set the bar: a startup product, not a class demo. The AI added competition, cost data and security to the plan."),
    "S01-P09": ("Requirements", "Context", "Stated the problem and the market gap in my own words: no tool gives architects live total cost from Revit, which causes back-and-forth with contractors."),
    "S01-P10": ("Requirements", "Gate", "Asked for a use case study before a prototype. It became docs/use-cases.md: personas, UC1–UC9 with acceptance criteria."),
    "S01-P11": ("Design", "Challenge", "Challenged the proposed TypeScript/Node backend. The AI answered that Postgres was already the database, then switched the API to C#."),
    "S01-P12": ("Design", "Challenge", "Challenged again: every layer had to be justified. The AI admitted it picked tools before the requirements and rebuilt the choice from requirements R1–R8 (architecture.md)."),
    "S01-P13": ("Implementation", "Delegate", "Approved the architecture and asked for a prototype."),
    "S01-P14": ("Planning", "Gate", "I interrupted the AI's scaffolding command before it ran."),
    "S01-P15": ("Planning", "Gate", "Stopped coding in favour of a build plan, specs and skills, explicitly to cut tokens and raise quality. This set the plan → spec → build workflow for the whole project."),
    "S01-P16": ("Planning", "Scope", "Precise scope with a hard limit: write the plan, use cases, architecture, specs and skills, and \"No app code yet\". Produced PLAN.md, use-cases.md, architecture.md, specs 01–08, CLAUDE.md and 5 skills."),
    "S01-P17": ("Operations", "Status", "Where the files are on disk."),
    "S01-P18": ("Operations", "Constraint", "Moved the repo to ~/Downloads."),
    "S01-P19": ("Operations", "Run", "Opened the folder from the terminal."),
    "S01-P20": ("Implementation", "Delegate", "Started implementation against the plan; the AI proposed M0–M5 for that night."),
    "S01-P21": ("Implementation", "Delegate", "Asked for parallel agents. Because the plan had a dependency order and a shared contract (spec 01), M3, M4 and M5 could run as three independent sub-agents (briefs below)."),
    "S01-P22": ("Design", "Challenge", "Questioned Docker. The AI separated the planned use (Postgres locally, shipping containers) from what was incidental, and kept it."),
    "S01-P23": ("Implementation", "Delegate", "Accepted the explanation and continued."),
    "S02-P01": ("Planning", "Context", "Resumed the project in a new session. CLAUDE.md and PLAN.md gave the AI the full context without re-explaining."),
    "S02-P02": ("Planning", "Gate", "Asked for an audit plus a plan instead of new features. It became v2: milestones M8–M13 in PLAN.md."),
    "S02-P03": ("Implementation", "Delegate", "Approved the v2 plan."),
    "S02-P04": ("Design", "Constraint", "Added a UX requirement: a clean, intuitive dashboard. It became the M13 dashboard milestone."),
    "S02-P05": ("Operations", "Status", "The agents were still running."),
    "S02-P06": ("Design", "Verify", "Noticed Azure in the work. The AI had picked a cloud provider I never chose."),
    "S02-P07": ("Design", "Correct", "Rejected Azure. Vendor choice is mine, not the AI's."),
    "S02-P08": ("Design", "Correct", "Pointed to AWS. The deployment was redone as an AWS CDK app (ECS Fargate + RDS)."),
    "S02-P09": ("Design", "Context", "Raised a trade-off (Azure's AI services). Kept AWS: AI services can be reached from any cloud, and v3 plans AWS Bedrock."),
    "S02-P10": ("Testing", "Run", "Built and ran the full stack myself to see it."),
    "S02-P11": ("Testing", "Run", "Started the stack in the background."),
    "S02-P12": ("Design", "Correct", "Rejected the first v2 UI after using it: too busy, too generic. The old design was kept as git tag ui-v2-drawing-sheet; spec 05 was rewritten as a quiet design system (\"one number first\")."),
    "S02-P13": ("Testing", "Verify", "Checked for the redesign. It wasn't visible because its agent was still working in its own copy."),
    "S02-P14": ("Planning", "Status", "Asked what was left. The answer put testing inside Revit first; it is still the top open item."),
    "S02-P15": ("Requirements", "Research", "Raised live prices through RAG or MCP. It was deferred to v3 with data governance first."),
    "S02-P16": ("Operations", "Retry", "Interrupted and resent."),
    "S02-P17": ("Requirements", "Research", "Same question, resent."),
    "S03-P01": ("Testing", "Run", "Ran the app to look at it."),
    "S04-P01": ("Testing", "Run", "Ran the app to look at it."),
    "S04-P02": ("Operations", "Run", "Stopped the app."),
    "S05-P01": ("Planning", "Context", "Brought in patterns from another course project (ITAI 5160, FitWise) as a reference for structuring v3."),
    "S05-P02": ("Requirements", "Scope", "Proposed RAG, Spark and an ML layer, and named integration with how architects and contractors already estimate as a requirement."),
    "S05-P03": ("Requirements", "Constraint", "Put security first: is data shared or trained on? This led to v3 rule 1: spec 09 (data governance) is written before any ML or RAG code."),
    "S05-P04": ("Planning", "Gate", "Required a market test of every idea: tools, business, competitors, what's not needed or missing. It shaped the v3 scorecard and the \"not competing on\" list in PLAN.md."),
    "S05-P05": ("Planning", "Research", "Asked for the closest competitor. The answer was Nezo."),
    "S05-P06": ("Planning", "Research", "Set the competitive bar. A Haiku sub-agent read Nezo's own site (brief below)."),
    "S05-P07": ("Requirements", "Research", "Asked how to reach customers for interviews."),
    "S05-P08": ("Requirements", "Correct", "Rejected the AI's contacts: none of them work in construction. It admitted it overreached and switched to cold outreach to estimators, preconstruction managers and BIM managers."),
    "S05-P09": ("Requirements", "Correct", "Frustration at the same mistake."),
    "S05-P10": ("Requirements", "Research", "Asked whether interviews are always needed."),
    "S05-P11": ("Planning", "Constraint", "Committed to running it like a real startup: the beta launch milestone L comes before any v3 feature."),
    "S05-P12": ("Planning", "Scope", "Ambition without a filter. It produced a long list that the market test then had to cut."),
    "S05-P13": ("Requirements", "Research", "Asked where the data comes from: the hard constraint for any ML."),
    "S05-P14": ("Implementation", "Delegate", "Approved. A Haiku sub-agent verified the free sources (brief below); the result became spec 10 and the BLS PPI and NC SCO fetchers in tools/data/."),
    "S06-P01": ("Design", "Research", "Asked whether the architecture extends to Rhino."),
    "S06-P02": ("Design", "Scope", "Approved a spec with a stated rationale (Rhino fits early design) and a stated limit (less detailed pricing than Revit). It became spec 11 and milestone M19."),
    "S07-P01": ("Documentation", "Context", "Deadline only. The AI searched ~/Downloads for the project, then read CLAUDE.md, PLAN.md and git status to see where it stood."),
    "S07-P02": ("Documentation", "Context", "Pasted the full assignment brief as the specification for the submission. Everything in this session was checked against it, including an independent Sonnet review."),
}

# Prompts that show control over the AI: corrections, challenges, gates.
ANN.update({
    "S07-P13": ("Planning", "Context", "Asked if CostLive was ready for Rhino. The AI checked the spec (06) and the code: the spec existed, the connector didn't."),
    "S07-P14": ("Implementation", "Gate", "Approved M19, the Rhino connector, against spec 06."),
    "S07-P15": ("Testing", "Context", "Added a constraint: the Revit add-in must also be tested in a Parallels Windows VM."),
    "S07-P16": ("Operations", "Run", "Status check on the VM setup."),
    "S07-P17": ("Testing", "Gate", "Required a real live test inside Revit, not just the fake Revit host."),
    "S07-P18": ("Implementation", "Context", "Asked if the Rhino plug-in was ready to run."),
    "S07-P19": ("Implementation", "Gate", "Approved building the Rhino 8 plug-in and testing it live on the Mac."),
    "S07-P20": ("Design", "Correct", "Rejected the block test model: an estimating tool needs real floors, walls and layers. Led to the layered sample office."),
    "S07-P21": ("Design", "Scope", "Asked for a second sample: a wood-stud modern farmhouse (an original design in that style), which tested the wood rules."),
    "S07-P22": ("Requirements", "Challenge", "Questioned whether the app supports the real design process: starting a project, designing live, decision moments. Led to the New project flow and the structural systems comparison."),
    "S07-P23": ("Implementation", "Gate", "Approved both features: New project and structural systems."),
    "S07-P24": ("Testing", "Context", "Revit 2027 was installed in the VM; the live Revit test could start."),
    "S07-P25": ("Testing", "Gate", "Allowed the AI to close Revit so the add-in could install."),
    "S07-P27": ("Operations", "Gate", "Approved the push. CI passed."),
    "S07-P28": ("Documentation", "Context", "Asked what was left for the class. The AI checked the rubric: this log was out of date and new screenshots were missing."),
})

ANN.update({
    "S07-P30": ("Documentation", "Scope", "Asked to see the screenshots and for a live demo video of the app in Revit and the dashboard, not a slideshow of stills."),
    "S07-P31": ("Operations", "Run", "Status check while the AI was setting up the recording in the VM."),
    "S07-P32": ("Documentation", "Gate", "Approved a hands-off recording of the Rhino and Revit views, with a clean, professional frame and nothing distracting in the background."),
})

KEY_MOMENTS = [
    ("S07-P20", "S07-P22", "Rejected a block test model and questioned the design workflow; led to real sample buildings, New project and structural systems"),
    ("S07-P17", None, "Required a real live test in Revit 2027 in a VM, not only the fake host"),
    ("S01-P11", "S01-P12", "Challenged the stack twice until every choice traced to a requirement"),
    ("S01-P14", "S01-P16", "Interrupted code generation; plan, specs and skills first, \"No app code yet\""),
    ("S01-P21", None, "Parallel agents, possible only because the plan had a dependency order and a shared contract"),
    ("S02-P06", "S02-P08", "Rejected the AI's Azure choice; AWS"),
    ("S02-P12", None, "Rejected the first UI; quiet redesign, old design kept as a git tag"),
    ("S05-P03", "S05-P04", "Security and a market test required before any ML/RAG work"),
    ("S05-P08", None, "Rejected wrong-audience interview advice"),
]

RETRO = [
    ("S01-P01", "ok i wannt to build my cost in revot and arhitectural cost estimation app",
     "I want to build a Revit-connected tool that shows architects the live construction cost of their model while they design. "
     "Users: project architects (primary), firm principals, contractors' preconstruction managers. Constraints: I develop on a Mac with no Windows "
     "machine; Revit 2025/2026; no licensed cost data. Before any code: ask me what you need to know, then propose scope options with trade-offs.",
     "States users, constraints and the first deliverable, which removes the guessing round trip."),
    ("S01-P11/P12", "why c# and/.NET like this is so random. find the best possible archiecture we could use for this. even why a react front end?",
     "List the requirements that drive the architecture first (runs inside Revit, < 1 s updates, exact money math, firms isolated, viewable outside Revit). "
     "Then, per layer, give the choice, two rejected alternatives and the requirement that decides it, as a table. Don't pick anything a requirement doesn't justify.",
     "This is what the two challenges achieved in the end; asked this way, it takes one prompt."),
    ("S01-P21", "cant you deploy deifferent agents to work on diff tasks at once?",
     "Run M3, M4 and M5 as parallel sub-agents, each in its own branch. Each agent reads CLAUDE.md, its milestone in PLAN.md and only the specs listed there, "
     "builds against spec 01 without changing it, runs its tests, and reports the commit hash and test counts. I'll review each before you merge.",
     "Adds the review gate and the evidence (commit, test counts) that I later learned to ask for."),
    ("S02-P04", "i want a very nice looking app by the way. a very nice intuitive dashboard",
     "Dashboard goal: an architect sees one number (the total vs. budget) at a glance, inside a narrow Revit panel. Calm and neutral: color only for budget status, "
     "no card boxes, light and dark, WCAG AA. Show me screenshots of the overview before building the other screens.",
     "Would likely have avoided the rejected \"very claude looking\" first version."),
    ("S05-P12", "maybe you should i just really want to plan for an app that is unstoppable and different. can make wonders.",
     "For each v3 idea, score it on value to the architect, data we can actually get, build cost and risk, and cut anything that doesn't move the speed, accuracy, "
     "contractor loop, firm scale or decisions axes. Keep the list to the five highest.",
     "Asks for a filter up front instead of a wish list."),
    ("S02-P13", "where is the redesign>",
     "Show me the redesign's commit hash, the screenshots and the test results; don't merge it until I've seen them.",
     "Turns a status question into a verification step."),
]

ANN.update({
    "S07-P03": ("Operations", "Run", "Opened the log to review it."),
})
