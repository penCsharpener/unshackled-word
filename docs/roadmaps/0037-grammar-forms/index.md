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

Done: 0037.1 – 0037.8f (0.22.0 – 0.22.16; 0037.7f shipped as 0.22.15). Next: 0037.9. Components `ParadigmTable`, `ParadigmTableGroup`, `FormChip`, `FormVersePanel` approved.

Deviations kept so far (check in the final review):

- λύω has 29 NT codes (the plan said 33).
- Key columns of `LemmaForms` are wider than in 03-data-model.md; extra CHECKs; `LemmaFormRebuilds.Skipped`.
- A lemma with several parts of speech: the most frequent keeps the plain `LemmaKey`, the others get ` (adjective)` etc.
- Hebrew `Form` is stored without cantillation (= `FormKey`); 10,136 Hebrew words skipped with a reason (mostly preposition + suffix pronoun).
- `LemmaForms_UQ` includes `Suffix` since migration 0068.
- Only confirmed rows count as attested for added forms; an addition that becomes attested stays in `LemmaFormAdditions` and is not shown.
- LXX: the nt-form prefill does not refresh per lemma; the status shows `stale` and a full rebuild is needed.
- `LemmaFormGlosses.AgentRunId`, run report table `LemmaFormGlossRunItems`, status `rejected`; the run selection is stored in `AgentRuns.BibleBookId` (language × 100 + part-of-speech index), to be reviewed.
- No live `form-gloss` AI run yet (needs a logged-in maintainer).
