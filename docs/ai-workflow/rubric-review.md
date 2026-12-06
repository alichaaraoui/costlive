# Independent rubric review (session 07)

**Why:** the model that wrote the submission docs (Claude Opus 5.5) shouldn't be the one to judge them. A Claude Sonnet 5.5 sub-agent was given the course rubric and the repo, read-only, with no access to the conversation. It was asked to grade each required item and, most importantly, to check every claim in the README and `ai-workflow.md` against the prompt log.

**Prompt given to the reviewer (summary):** "You are grading a student's final project… Be a strict, fair grader. READ ONLY… Report: (1) each required item PRESENT / WEAK / MISSING; (2) any claim in README or ai-workflow.md NOT supported by the prompt log or the repo; (3) broken links; (4) the 5 highest-value fixes."

## What it found, and what was done

| Finding | Verdict | Action |
|---|---|---|
| "Yes, build M0" and "Yes, commit it" were quoted as CostLive prompts but aren't in the CostLive log; they came from a different project's session | **Correct: the AI author mixed up sessions** | Replaced with real CostLive prompts ("ok do all the phases now", "ok keep going", "ok go do this") |
| "we are only flagging, never saying for sure" isn't in the log (it was from the same other project) | **Correct** | Removed |
| Several prompts were quoted cleaned up or paraphrased ("why is the backend typescript node", "outdo them 10 fold", "none of these people work on construction") while the log keeps typos | **Correct** | Every prompt quote was replaced with the exact text and checked against the log by a script |
| The "AI chose Node with no reasoning" story left out that the AI correctly answered Postgres was already the database | **Correct, fairer** | Iteration 2 now includes the AI's correct answer before the admission |
| "8 specs" in one place, "11" in another | Both true at different times | Clarified: 8 at the start, 11 by v3 |
| "3,700 lines of specs" | **Wrong:** the specs are about 2,800 lines (3,700 includes the other docs) | Corrected |
| "Agent reported the redesign as done while still running" goes beyond the log | **Correct:** the log shows the redesign wasn't visible yet, not a false "done" | Reworded to what the log shows |
| "CI red for a month" had no evidence in the repo | **Correct** | Cited GitHub Actions run 41779082010 and the date |
| Session 07 claimed a pasted brief the log didn't show | **Partly:** the reviewer saw an early export; the brief was pasted while the agent was working, and the exporter missed queued prompts | Exporter fixed to include prompts queued mid-turn (3 recovered across all sessions, after filtering out system notifications); the log now shows the brief |
| The UI/UX plan was thin in the README | Fair | Added a "UI and UX design" section to README §2 pointing to spec 05 |
| Every model is from one vendor (Claude) | Fair | Stated in the README reflection as a limitation |
| Nothing was committed yet | Correct at review time | Committed and pushed with the fixes |

## Takeaway

The reviewer caught a **real AI error in the documentation about AI errors**: the author model pulled two quotes from the wrong session. Prose that sounds right isn't evidence. Checking every quote mechanically against the source log (a script, not a re-read) is what made the docs trustworthy.
