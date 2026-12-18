# Roadmap 0037: Grammatik (forms per lemma)

Folder roadmap (see the `roadmap-folder` skill): open only the file you need.

| File | Content |
|---|---|
| [01-goal.md](01-goal.md) | What is missing (counts), end state, out of scope |
| [02-decisions.md](02-decisions.md) | Maintainer decisions from the interview, plan decisions open for review, code findings |
| [03-data-model.md](03-data-model.md) | Alternatives for the curated forms table (for review), DDL of `LemmaFormGroups`, `LemmaForms`, `LemmaFormAdditions` (maintainer-added forms), `LemmaFormGlosses`, rebuild |
| [04-paradigms.md](04-paradigms.md) | Table layouts per part of speech, Greek and Hebrew; cell content |
| [05-api-ui.md](05-api-ui.md) | Code layout, endpoints, pages, components |
| [06-tasks.md](06-tasks.md) | Task table (backend and frontend woven) |
| [07-risks.md](07-risks.md) | Risks worth naming before starting |
| [click-dummy.html](click-dummy.html) | Click dummy of `/grammar` (mock data, light/dark, mobile) |

## Status (2026-12-19)

Approved (data model option A, click dummy). Done: 0037.1, 0037.1f, 0037.2, 0037.2f (0.22.0–0.22.3). Next: 0037.3. The maintainer approved the components `ParadigmTable`, `ParadigmTableGroup` and `FormChip` for 0037.3f.
