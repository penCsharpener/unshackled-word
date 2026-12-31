# Roadmap 0046: Dashboard on /bible

Folder roadmap (see the `roadmap-folder` skill): open only the file you need.

| File | Content |
|---|---|
| [01-goal.md](01-goal.md) | What is missing, end state, out of scope |
| [02-decisions.md](02-decisions.md) | Decisions, plan assumptions, findings in the code |
| [03-layout.md](03-layout.md) | Page structure per role, cards, link groups, components |
| [04-stats-and-api.md](04-stats-and-api.md) | How each number is counted, the two new endpoints |
| [05-tasks.md](05-tasks.md) | Task table |
| [06-risks.md](06-risks.md) | Risks |
| [click-dummy.html](click-dummy.html) | Draft of the page with a switch for the five views (sample data) |

## Status (2026-12-31)

Draft approved by the maintainer (2026-12-31), including the three new components. Implementation in progress.

- 0046.1f and 0046.2f done (0.31.0, one commit because they share files).
- 0046.4f done (0.31.1). Deviation: `vocab/courses` does not tell whether a user has cards at all, so a new user reads "Keine Karten fällig" with the first step instead of "Noch keine Karten". Cards stack below 64rem (existing breakpoint) instead of 60rem.
- 0046.3 and 0046.5 (backend) done (0.31.2, one commit because they share test files). Deviation: `agent` counts all open proposals including `lxx-tag` runs, and `lxx` counts the open units of the page "LXX prüfen", so that both equal their pages.
- 0046.3f and 0046.5f done (0.31.3, one commit because they share files). Deviation: "Letzte 4 Wochen" is also hidden when all 28 days are empty although there was activity before.
