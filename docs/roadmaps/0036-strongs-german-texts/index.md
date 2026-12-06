# Roadmap 0036: German texts of Strong's entries

Folder roadmap (see `.claude/skills/roadmap-folder`): open only the file you need. Short note roadmap: one design file with the phases as rows.

| File | Content |
|---|---|
| [01-design.md](01-design.md) | Maintainer decisions, table `StrongsGermanTexts`, display rule, API shape, seed, the three phases |

## Status (2026-12-06)

- Phase 1 done (0.20.0): migration 0064, repository, Strong's summary fields `lexiconText` / `dictionary`, seed `strongs-german/texts.csv` (export, import, preview, SeedDb verb `strongs-german-seed`, setup step), tests.
- Phase 2 done (0.20.1): migration 0065 (mode `strongs-german`, `StrongsGermanRunItems`), prompt `strongs-german-v1`, validator, on-demand translate, bulk run (estimate/start/report), approve/edit/reject endpoints, tests; seed licence file `assets/seed/strongs-german/LICENSE.md`.
- Phase 3 (UI, Importe card, About attribution) open.
