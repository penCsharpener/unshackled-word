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

Draft approved by the maintainer (2026-12-31), including the three new components. All rows implemented; review 0046.6 done.

- 0046.1f and 0046.2f done (0.31.0, one commit because they share files).
- 0046.4f done (0.31.1). Deviation: `vocab/courses` does not tell whether a user has cards at all, so a new user reads "Keine Karten fällig" with the first step instead of "Noch keine Karten". Cards stack below 64rem (existing breakpoint) instead of 60rem.
- 0046.3 and 0046.5 (backend) done (0.31.2, one commit because they share test files). Deviation: `agent` counts all open proposals including `lxx-tag` runs, and `lxx` counts the open units of the page "LXX prüfen", so that both equal their pages.
- 0046.3f and 0046.5f done (0.31.3, one commit because they share files). Deviation: "Letzte 4 Wochen" is also hidden when all 28 days are empty although there was activity before.
- 0046.6 done (0.31.4, review).
  - Fixed: browsers that report an outdated zone name (`Asia/Calcutta` and 17 more) silently got their days in UTC; on a phone the count cut "Druckvorschläge" in two, it now stands below the label. Added: render-count test over all cards, picker and links; Bruno requests; entries in `docs/claude`.
  - Kept: `agent` equals the page only up to its limit of 50 runs. A bulk tick is recognised by the rows that exist now, so unticking can turn its rest into activity. The pace divisor counts the first day. `DayBars` is a read-only slider with SVG bars. Counts vanish after an error.
  - Kept: checking the time zone reads `pg_timezone_names` (about 11 ms per request); the activity query takes about 30 ms for a complete read-through. No cache needed.
