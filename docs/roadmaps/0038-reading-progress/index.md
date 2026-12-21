# Roadmap 0038: Reading progress per verse

Folder roadmap (see the `roadmap-folder` skill): open only the file you need.

| File | Content |
|---|---|
| [01-goal.md](01-goal.md) | What is missing, end state, out of scope |
| [02-decisions.md](02-decisions.md) | Decisions and code findings |
| [03-data-model.md](03-data-model.md) | `ReadingPasses`, `ReadingPassVerses`, rules for marking and undo |
| [04-api.md](04-api.md) | Code layout and endpoints under `api/reading` |
| [05-ui.md](05-ui.md) | Reader column, "read up to here", floating button, both rings, overview page, new components |
| [06-tasks.md](06-tasks.md) | Task table (backend and frontend woven) |
| [07-risks.md](07-risks.md) | Risks worth naming before starting |
| [Click dummy](../../drafts/reading-progress.html) | All drafts; number 6 is the chosen one |

## Status (2026-12-21)

Done: 0038.1 (0.23.0, migration 0074), 0038.1f (0.23.1), 0038.1b (0.23.2, migration 0075), 0038.2f (0.23.3), 0038.3 and 0038.4 (0.23.4), 0038.5f (0.23.5), 0038.3f and 0038.4f (0.23.7), 0038.6f (0.23.8), 0038.8 (0.23.9, done before 0038.7), review fixes (0.23.10). Open: the phone test 0038.7 by the maintainer; try there whether the verse grid of `/reading` can be scrolled past in long chapters.

Additions to the plan: the PUT takes an optional `language` (`de`/`en`) for the name of a new read-through, `read` is required, and the chapter GET also returns `passName`. If a user has only inactive read-throughs, the first tick creates "Durchgang N" with the next number.

Review of 0038 (2026-12-21), kept deviations: 0038.8 was done before 0038.7. On a complete chapter the floating button opens the next one. The verse ring has no "whole chapter" button (the action ring has it). A failed save takes back its ticks at once and announces it even after the reader has moved on; the reload follows when no other save is waiting. No resume line above the first verse of a chapter. "Weiterlesen" exists only for the active read-through. An inactive one that was never finished is continued with "Wieder öffnen".

Decided 2026-12-21: choosing a finished read-through in the switcher only shows it (0.23.11); only "Wieder öffnen" reopens it and drops its end date.

Not checked yet for 0038.1f: touch dragging on a real phone, and the mapping editor, side panels and syntax arcs side by side with the number column (they sit outside the indented paragraph, so no change is expected).

After migration 0075 an existing database has the words of Revelation 22:21; its mapping and morphology are in the repo seed and arrive with the next import on `/edit/imports`.
