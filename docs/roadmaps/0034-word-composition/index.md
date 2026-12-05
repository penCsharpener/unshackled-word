# Roadmap 0034: Word composition ("Gebildet aus")

Folder roadmap (see `.claude/skills/roadmap-folder`): open only the file you need.

| File | Content |
|---|---|
| [01-goal.md](01-goal.md) | What is missing (counts), end state, out of scope |
| [02-decisions.md](02-decisions.md) | Requirements, maintainer decisions (2026-12-06), plan decisions, code findings, open question |
| [03-data-model.md](03-data-model.md) | Key-based tables, `StrongsDictionary`, run report, kinds, keys vs id fallback |
| [04-seed.md](04-seed.md) | CC0 repo seed (same keys as the tables), setup catalog steps, STEP re-import |
| [05-text-parse.md](05-text-parse.md) | Pre-fill: Strong's dictionaries first, Abbott-Smith second, number mapping, re-runs, golden pairs |
| [06-ai-mode.md](06-ai-mode.md) | Agent mode `composition`: selection, package, prompt, validator, review, cost limits |
| [07-vocab.md](07-vocab.md) | Vocab roots as source, candidates, prompt context, priority, write-back |
| [08-api.md](08-api.md) | Public and maintainer endpoints, contracts |
| [09-ui.md](09-ui.md) | "Gebildet aus" list, review and edit, coverage view, seed jobs |
| [10-tasks.md](10-tasks.md) | Task table (backend and frontend woven, model tier per row) |
| [11-risks.md](11-risks.md) | Risks worth naming before starting |

## Status (2026-12-06)

Planned, nothing implemented. Written from the maintainer's written requirements; the six open questions of the
first draft were decided on 2026-12-06 ([02-decisions.md](02-decisions.md)): state line for unchecked entries,
Aramaic → Hebrew roots, Strong's dictionaries (Open Scriptures) as the first text source, text-parse confirmed
without review, write-back to missing or wrong vocab roots, keys instead of ids (subject to the 0034.1 measurement).
The roadmap starts at version 0.19.0 with 0034.2.
