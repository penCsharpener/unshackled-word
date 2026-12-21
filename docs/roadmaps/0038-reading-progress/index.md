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

Done: 0038.1 (0.23.0, migration 0074), 0038.1f (0.23.1), 0038.1b (0.23.2, migration 0075), 0038.2f (0.23.3), 0038.3 and 0038.4 (0.23.4), 0038.5f (0.23.5; the ring gets its overview and verse ring entries with 0038.3f and 0038.6f). Next: 0038.3f.

Additions to the plan: the PUT takes an optional `language` (`de`/`en`) for the name of a new read-through, `read` is required, and the chapter GET also returns `passName`. If a user has only inactive read-throughs, the first tick creates "Durchgang N" with the next number.

Not checked yet for 0038.1f: touch dragging on a real phone, and the mapping editor, side panels and syntax arcs side by side with the number column (they sit outside the indented paragraph, so no change is expected).

After migration 0075 an existing database has the words of Revelation 22:21; its mapping and morphology are in the repo seed and arrive with the next import on `/edit/imports`.
