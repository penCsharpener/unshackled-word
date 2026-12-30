# Roadmap 0045: Word groups

Folder roadmap: open only the file you need.

| File | Content |
|---|---|
| [01-goal.md](01-goal.md) | End state, decisions, out of scope |
| [02-design.md](02-design.md) | DDL, matching, API, seed, screens |
| [03-tasks.md](03-tasks.md) | Task table |
| [04-risks.md](04-risks.md) | Risks |

## Status (2026-12-30)

0045.1, 0045.2, 0045.3 and 0045.5 implemented (0.30.0 to 0.30.3, migration 0091). Open: 0045.4 and 0045.6.

Deviations kept: one file `color-layers/groups.csv` instead of two; all groups are exported, used or not. A group changed here keeps its values on a later import (the change sets `CreatorUserId`); the import deletes no group.
