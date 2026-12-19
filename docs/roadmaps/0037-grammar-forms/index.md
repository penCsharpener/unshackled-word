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

Done: 0037.1 – 0037.9 (0.22.0 – 0.22.17; 0037.7f shipped as 0.22.15, the double-accent merge as 0.22.14, gate and review as 0.22.17). Components `ParadigmTable`, `ParadigmTableGroup`, `FormChip`, `FormVersePanel` approved; `GrammarFormsSection` and the page-local `/grammar` parts registered in `Components.md`.

Done: 0037.10 – 0037.12 (0.22.21 – 0.22.25; gate and review as 0.22.25): review status of added forms (migration 0071), maintainer view of proposals, agent mode `form-fill` (migration 0072), run card and review tab "Formen-Vorschläge"; 0.22.26: new runs skip slots answered "no such form" (migration 0073, `ExpectedMigration` 73). `FormFillRunCard`, `FormFillReviewSection`/`FormFillReviewRow` registered in `Components.md`.

Deviations kept so far (check in the final review):

- λύω has 29 NT codes (the plan said 33).
- Key columns of `LemmaForms` are wider than in 03-data-model.md; extra CHECKs; `LemmaFormRebuilds.Skipped`.
- A lemma with several parts of speech: the most frequent keeps the plain `LemmaKey`, the others get ` (adjective)` etc.
- Hebrew `Form` is stored without cantillation (= `FormKey`); 10,136 Hebrew words skipped with a reason (mostly preposition + suffix pronoun).
- `LemmaForms_UQ` includes `Suffix` since migration 0068.
- Only confirmed rows count as attested for added forms; an addition that becomes attested stays in `LemmaFormAdditions` and is not shown.
- LXX: the nt-form prefill does not refresh per lemma; the status shows `stale` and a full rebuild is needed.
- `LemmaFormGlosses.AgentRunId`, run report table `LemmaFormGlossRunItems`, status `rejected`.
- Kept after review: the gloss run selection lives in `AgentRuns.BibleBookId` (language × 100 + part-of-speech index, `FormGlossSelection`), like `vocab-form`/`vocab-root` (course id) and `composition` (language id); no FK on that column, documented in the `Mode` column comment of migration 0069; a test pins the stored values (lists are append-only). A separate column would need migration 0070 for no gain. The generic run list on Wartung → KI-Läufe shows such runs with a meaningless verse range, as it already does for the vocab and composition runs.
- Greek double-accent spellings (ἀπέστειλέν) merge into the single-accent form key (0.22.14, maintainer request): a double-accent spelling is only displayed when no single-accent spelling exists.
- No live `form-gloss` AI run yet (needs a logged-in maintainer).
- The ai/human column of `LemmaFormAdditions` is `Origin` (`Source` stays the free-text reason). Every maintainer edit saves confirmed/human and keeps the run id (so the run report counts edits); a maintainer POST of an open or rejected proposal confirms that row. Seed import never overwrites a confirmed row, never revives a rejected one and no longer refreshes local confirmed rows; proposals are exported flagged, rejected rows not.
- form-fill run settings reuse the `AgentRuns` columns like form-gloss runs: language × 100 + part of speech in `BibleBookId` (`FormGlossSelection`), group cap in `ToRefId`, includeRejected (re-ask rejected and `null`-answered slots) in `IncludeConfirmed`; the table filter lives in `LemmaFormFillRuns`. KI-Läufe scope label `forms:grc/verb` ("Formen · Griechisch · Verb"). Checked in both directions (start, resume, report, scope label).
- form-fill answers `null` are stored only in the run report (`LemmaFormFillRunItems`); since 0.22.26 (migration 0073) a new run skips every slot any earlier run answered `null` unless the re-ask option is set (groups left with no slot are not planned and do not count towards the cap); a resume skips the groups the run has answered (they count towards the cap). Slots exist only for unsuffixed verb cells (nominal and suffixed tables have none), so the run items key has no `Suffix`.
- Hebrew slot derivation is unit-tested only. No live `form-fill` AI run yet.
- The review list filters by table in memory (`tableFilter`, unpaged read, then paged); status counts ignore the table filter.
- The `Mode` column comment of 0071 did not spell out the form-fill encoding; migration 0073 rewrites the `Mode`, `BibleBookId`, `FromHebRefId`, `ToHebRefId` and `IncludeConfirmed` comments for every mode.

Gate 0037.12 (2026-12-19, 0.22.25):

- Migrations 0071 and 0072 run twice by hand without error; the migration project on the dev DB: "No new scripts need to be executed"; health check `migrations` healthy with `ExpectedMigration` 72. `rg -n "TODO 0037" src`: nothing. en strings: every de key has an en key (script over both objects). `Components.md` lists the new page parts. `bun run check`: clean (Biome only the 10 known warnings in unrelated files, type check, 1731 vitest tests).
- Backend tests: Domain 793/793, McpServer 53/53; failures only the known ones (Application: AgentPromptExample/AgentPromptProvider greek-v2; Infrastructure: LxxReview, LxxAgent, AiKeyStorage, SyntaxChapter, VocabSeed, VocabSession, Composition*/VocabCompositionSync (that class cannot resolve its DB host here); WebApi: DqCompositionChecks, UserAdmin; SeedDb: StrongsCompositionRunner). All form-fill and addition review tests pass, the DB tests included.
- Review fixes (0.22.25): resume of a form-fill run no longer re-asks the groups it has answered (and no longer moves past the group cap when answered groups lost their empty slots); a maintainer edit keeps the run id and the run report counts confirmed, edited and rejected proposals (risk "AI-proposed forms look plausible"); the review list's table filter and enrichment got an endpoint-level test; the import card's rules text describes the new seed rules; docs (`architecture.md`, `decisions-features.md`, `05-api-ui.md`) updated.

Gate 0037.9 (2026-12-19, 0.22.17):

- `rg -n "TODO 0037" src`: nothing. Version bumped per row (0.22.0 … 0.22.16, one commit each). en strings: every de key has an en key. `bun run check` (Biome, type check, 1717 vitest tests) clean.
- `EXPLAIN ANALYZE` on the dev DB, lemma read of `H7200 רָאָה` (228 rows, 156 code × suffix cells): group by `LemmaFormGroups_Key_UQ` index scan 2.1 ms, forms by `LemmaForms_Group_idx` index scan + sort 0.6 ms, glosses 0.02 ms.
- Search: the query behind `GET api/grammar/lemmas?q=` reads every group of a language (14,409 rows, 165 ms with the German gloss subquery; 5 ms without). Fixed in 0.22.17: the endpoint caches the group list per language for 5 min (`IMemoryCache`, as long as `Cache-Control` lets a shared cache keep the answer); unknown languages answer empty without a read. The cached entries carry the folded lemma, transliteration and gloss words (`LemmaSearch.Prepare`), and Strong's tokens skip keys of the other letter before the regex: warm requests on the dev stack take 15–30 ms (`q=lu`, `q=G3089`), up to 60 ms for a short Strong's prefix (`q=G30`); the first request after 5 min about 0.55 s. Since 0.22.18 the German gloss is stored in `LemmaFormGroups."GlossDe"` (migration 0070, backfilled there; every rebuild refreshes it: full rebuild all groups, per-lemma refresh its groups), so the group read takes about 5 ms instead of 165 ms; the 5-minute cache stays for the folding work. Vocab meaning edits reach `GlossDe` with the next full rebuild.
- Review fixes (0.22.17): every writer of `LemmaForms` takes a transaction advisory lock (370_001, 2) first, so an added form and an LXX refresh of the same lemma wait instead of deadlocking (seen as `40P01` in the parallel DB tests); the LXX review link of the verse panel uses `LxxVerses.BibleBookId`/`Chapter`, the numbering `/edit/lxx/:bookId/:chapter` reads (checked, no change); lemma read cache headers checked (`public, max-age=300` anonymous, `private, no-store` for write roles, `Vary: Authorization, Cookie`).
- Docs: `architecture.md` feature lines (rebuild of all corpora, write lock, search cache), `decisions-features.md` entry with link to this roadmap.

