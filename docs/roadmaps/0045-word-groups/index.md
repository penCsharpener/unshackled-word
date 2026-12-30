# Roadmap 0045: Word groups

Folder roadmap: open only the file you need.

| File | Content |
|---|---|
| [01-goal.md](01-goal.md) | End state, decisions, out of scope |
| [02-design.md](02-design.md) | DDL, matching, API, seed, screens |
| [03-tasks.md](03-tasks.md) | Task table |
| [04-risks.md](04-risks.md) | Risks |

## Status (2026-12-30)

All rows done: 0045.1 to 0045.5 (0.30.0 to 0.30.4, migration 0091), 0045.6 review and docs (0.30.5).

Deviations kept: one file `color-layers/groups.csv` instead of two; all groups are exported, used or not. A group changed here keeps its values on a later import (the change sets `CreatorUserId`); the import deletes no group.

Found and fixed in the review (0.30.5):

- The group page names the colour layers that use the group (`layers` in the answer about one group, hidden layers left out; the design had promised the rules, which have no names).
- Saving a group asked for every lemma again; the lemma queries no longer hang below the colour layer keys.
- The number of rules of a group was stale after a rule or a layer was changed, and the groups after a seed import.
- Import report: groups kept because of a local change have their own list `conflictGroups`; layer conflicts overwrote it. The import preview shows a seed that holds only groups.
- The word filter of a rule writes common beginnings of the numbers once (1,000 Hebrew numbers: 12.7 s to 1.9 s in Postgres).

Open points:

- Every lemma is its own request (`strongsSummary`): the page of a group with some hundred words can reach the limit for anonymous readers (300 requests a minute, only with `RateLimiting:Enabled`); words above it show their number. Proposal: the answer about one group carries the lemmas.
- Names of groups need not be unique; two groups with the same name look the same in the rule editor.
- A rule saved at the moment its group is deleted answers 500 (foreign key), nothing is written.
