# 0034 · Tasks

A backend row is done only when its `f` row is done too. 0034.2 (the first code row) bumps the version to 0.19.0
(both `Directory.Build.props` and `src/UnshackledWord.Web/package.json`); every later row bumps the build number
(0.19.1, …) and ends with a local commit. Every row runs `dotnet build`, `dotnet test` and, for frontend rows,
`docker compose run --rm --no-deps unshackledword.web bun run check`, then rebuilds the web container.

Model tier per the agent-routing skill: **opus** for DDL, migrations, DB design and UI design, **sonnet** for
feature slices, **haiku** for mechanical rows.

## Slice 1: foundations

| # | Task | Model | Depends on | Done when |
|---|------|-------|-----------|-----------|
| 0034.1 | **Keys vs ids, measured.** On a copy (`uw_0034_test`) of the dev DB: generated `StrongsKey` + unique index, the two key tables, about 15,000 synthetic link rows; `EXPLAIN (ANALYZE, BUFFERS)` of the summary composition query and the coverage query ([03-data-model.md](03-data-model.md#keys-and-the-fallback)). Plans and timings into the index status; decide keys or the id fallback. No commit of code. | opus | — | The plans are recorded; summary query index-only and < 5 ms, coverage < 200 ms → keys; otherwise the fallback is written into 03-data-model.md and 04-seed.md before 0034.2. |
| 0034.2 | Migration `0063_StrongsComposition.sql` (key column on the lexicon, links, checks, `StrongsDictionary`, run items, `composition` mode, `strongs-dict` source); `ExpectedMigration` 63; `AgentModes.Composition`; `IStrongsCompositionRepository` (Dapper, by keys) with a DB test; check that every STEP importer still inserts with the generated column. Version 0.19.0. | opus | 0034.1 | Migration runs twice on a DB copy without error; a STEP lexicon re-import leaves composition rows untouched; CHECKs reject a bad kind, a missing component, a self link and a malformed key (DB test). |
| 0034.3 | `compositionState` + `composedOf` in `GetStrongsSummaryResponse` / `StrongsSummaryService` ([08-api.md](08-api.md)); service tests; backend spec draft and Bruno file. | sonnet | 0034.2 | `…/strongsSummary/strongs/G1577` returns `"composedOf":[]`, `"compositionState":"unchecked"`; a test with a hand-inserted set returns it in position order with counts. |
| 0034.3f | Remove the `comingSoon` stub; the four state lines ([09-ui.md](09-ui.md)); types, fixtures, i18n de/en (drop `composedOf.soon`), `StrongsStatsHeader.test.tsx` per state. | sonnet | 0034.3 | G1577 shows "Noch nicht ausgewertet." (desktop and 375 px); tests cover every state. |
| 0034.4 | Seed ([04-seed.md](04-seed.md)): `CompositionSeedLines`/`CompositionSeed`/`CompositionSeedService`, verb `composition-seed`, catalog step `composition-seed` (empty files with headers), manifest entry; round-trip test (identical after export → empty → import; second import 0 changes; `human` kept; unknown key counted). | sonnet | 0034.2 | Export writes sorted CSVs with keys only; the round-trip test passes; setup on an empty DB shows "nichts zu importieren". |
| 0034.4f | Setup page: `composition-seed` in `lib/setup/types.ts`, `testServer.ts`, i18n; test. | haiku | 0034.4 | `/edit/setup` lists the step with its state; the test passes. |

## Slice 2: text pre-fill

| # | Task | Model | Depends on | Done when |
|---|------|-------|-----------|-----------|
| 0034.5 | `StrongsDictionaryDownloader` (pinned commit, `temp/SeedData/OpenScriptures/`), pure `StrongsDictionaryParser`, `StrongsDictionaryImporter` filling `StrongsDictionary`, catalog step `strongs-dictionary` + setup page entries, About attribution ([05-text-parse.md](05-text-parse.md#source-1-strongs-dictionaries-open-scriptures)). Parser tests on short hand-written samples (header, `var`, padded `H05467`). | sonnet | 0034.2 | The dev DB holds 5,510 Greek and 8,670 Hebrew rows with a derivation (± what the files really have, recorded); a second run with the same commit changes nothing; no dictionary text lands in the repo. |
| 0034.6 | Pure `StrongsCompositionBuilder`: phrase rules, number → STEP key rule with ambiguity policy, Abbott-Smith second (reusing `VocabRootPrefill`), prefix table checked on the dev DB; golden pairs file (≈150 keys) and its test ([05-text-parse.md](05-text-parse.md#re-runs-and-regression)). Unit tests per phrase type and per mapping step. | sonnet | 0034.5 | All phrase and mapping tests pass; the golden test passes on the dev DB cache; H1254A and H1254B both get the derivation of H1254. |
| 0034.7 | `StrongsCompositionRunner` (derived step `strongs-composition`, rerunnable, replaces only `text-parse` rows of keys without a higher source), verb `composition-parse --dry-run` with report and diff to the previous run, endpoint `api/maintainer/composition/parse`; `StrongsLinkRunner` reads the `strongs-dict` pairs; catalog/planner tests. Coverage per source and language measured and written into the index status. | sonnet | 0034.4, 0034.6 | Counts recorded (no target numbers); a second run changes 0 rows; a `human` and an `ai` set survive a rerun (DB test); a builder change shows up in the dry-run diff. |
| 0034.7f | The real "Gebildet aus" list ([09-ui.md](09-ui.md)): kind labels, hedged label, links, count line, KI badge; `LemmaRow` proposed in chat first, then `Components.md`. Tests incl. a form-only part. | opus | 0034.7 | G1521 (εἰσάγω) shows εἰς · ἄγω with links and "n Mal in m Versen"; G1074 shows "abgeleitet von γένος"; desktop and 375 px. |

## Slice 3: AI extraction

| # | Task | Model | Depends on | Done when |
|---|------|-------|-----------|-----------|
| 0034.8 | Pure `CompositionPackage` (with the Strong's derivation and candidates) and `CompositionAnswerValidator` ([06-ai-mode.md](06-ai-mode.md)); prompts `composition-greek-v1.md`, `composition-hebrew-v1.md`. A test per validator rule. | sonnet | 0034.6 | Tests reject an unknown key, a form outside the table, a stem not last, a self link, a Greek `root`; accept an Aramaic → Hebrew `root` and the G0094 example. |
| 0034.9 | `CompositionRunService`/`Executor`/`RunRepository`, `AgentRunManager` dispatch, endpoints `api/maintainer/composition/runs` (estimate, start, report), AgentWorker `--mode composition` and mode-aware `resume`; stub-model tests. | sonnet | 0034.8 | A stub run over Greek ranks 1–50 writes proposals, rejects an invented key, flags `low`, stops at `MaxCostUsd`; `resume` of a vocab-root run calls the vocab executor; no confirmed row changes. |
| 0034.9f | Tab "Wortbildung" on Wartung with the run card and report. | sonnet | 0034.9 | The maintainer estimates and starts a 50-entry run and opens a flagged entry from the report. |

## Slice 4: vocab as help

| # | Task | Model | Depends on | Done when |
|---|------|-------|-----------|-----------|
| 0034.10 | `VocabCompositionSync` (vocab → composition, [07-vocab.md](07-vocab.md)), job endpoint, verb `composition-from-vocab`, call after the vocab seed import; priority rank SQL; root siblings in the package. | sonnet | 0034.7, 0034.9 | After a vocab seed import ἐκπορεύομαι has ἐκ + πορεύομαι (`vocab`); a disagreement with text-parse becomes a proposal; a second sync writes 0 rows; a run starts with the most frequent unchecked words. |
| 0034.10f | Button "Aus Vokabelwurzeln übernehmen" with job state. | haiku | 0034.10 | The maintainer starts the sync and sees counts. |
| 0034.11 | `CompositionVocabWriteBack` (translate, compare, preview/apply, [07-vocab.md](07-vocab.md#4-write-back-to-vocab-roots)), endpoint `api/maintainer/composition/to-vocab`; unit tests for the compare table. | sonnet | 0034.10 | A missing vocab root is inserted, a `manual` root is never changed, a different non-human root is only reported, a `vocab`-sourced set is never written back; a second apply writes 0 rows. |
| 0034.11f | Write-back preview and result list in the Wortbildung tab. | sonnet | 0034.11 | The maintainer previews, applies and opens a conflict in the vocab editor. |

## Slice 5: review, edit, coverage, seed jobs

| # | Task | Model | Depends on | Done when |
|---|------|-------|-----------|-----------|
| 0034.12 | Click dummy `click-dummy.html` ([09-ui.md](09-ui.md#click-dummy)), linked from `index.md`; components proposed in chat. | opus | 0034.7f | The maintainer approved the dummy or listed changes, which are applied. |
| 0034.13 | Review and edit endpoints ([08-api.md](08-api.md#maintainer)): entry read, `PUT` human set, proposals list, confirm (incl. bulk high), reject; cycle check; tests. | sonnet | 0034.9 | Confirming G0094's proposal makes it public; editing makes it `human`; a later AI run or text re-parse does not touch it; a cycle is refused with a message. |
| 0034.13f | Review list and the inline editor on the Strong's page, per the dummy; render-count tests for the list and the part rows. | opus | 0034.12, 0034.13 | The maintainer confirms, rejects and edits from both places; confirming one row re-renders only that row; signed out, no edit button. |
| 0034.14 | Coverage endpoint, seed export/import jobs and preview, data-quality group "Wortbildung"; tests. | sonnet | 0034.4, 0034.13 | Status counts add up to the lexicon size per language; export → import on a fresh DB restores identical data; data quality lists a hand-made drift row and a key missing in the lexicon. |
| 0034.14f | Coverage tiles and the "Text neu auswerten" job (with preview diff) in the Wortbildung tab; "Wortbildung" card on Importe with preview. | sonnet | 0034.14 | The maintainer sees "ungeprüft" drop after a run and sees the preview counts before importing. |
| 0034.15 | First real AI run per language, spot check of 100 random `ai` rows each and 100 `text-parse` rows (errors become golden pairs and builder fixes), results in `12-first-run.md`; seed commit; `docs/claude/architecture.md` entry; final opus review per agent-routing. | sonnet | 0034.11, 0034.14f | Accuracy and cost recorded, seed files committed, architecture note names tables, code, endpoints and the Open Scriptures source. |
