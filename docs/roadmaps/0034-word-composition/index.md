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
| [click-dummy.html](click-dummy.html) | Click dummy (0034.12): "Gebildet aus" with proposal, editor, states; Wartung tab with coverage, jobs, review list; reused and proposed components |

## Status (2026-12-06)

In progress: 0034.1 (measurement) and 0034.2 (schema, repository, 0.19.0) done; 0034.3 and 0034.3f done (0.19.1); 0034.4 and 0034.4f done (0.19.2); 0034.5 done (0.19.3); 0034.6 done (0.19.4); 0034.7 done (0.19.5, backend); 0034.7f done (0.19.6); 0034.8 done (0.19.7); 0034.9 and 0034.9f done (0.19.8); 0034.10 and 0034.10f done (0.19.9); 0034.11 and 0034.11f done (0.19.10); 0034.12 done; 0034.13 done (0.19.11, backend); 0034.14 done (0.19.12, backend); 0034.14f done (0.19.13); 0034.13f done (0.19.14). Written from the maintainer's written requirements; the six open questions of the
first draft were decided on 2026-12-06 ([02-decisions.md](02-decisions.md)): state line for unchecked entries,
Aramaic → Hebrew roots, Strong's dictionaries (Open Scriptures) as the first text source, text-parse confirmed
without review, write-back to missing or wrong vocab roots, keys instead of ids (subject to the 0034.1 measurement).
The roadmap starts at version 0.19.0 with 0034.2.

Seed import priority (0.19.16, maintainer decision): `CompositionSeed.Decide` replaces a differing local confirmed set only when the seed set's source ranks equal or higher (`human` > `ai` > `vocab` > `text-parse`); otherwise it is kept and counted as `keptHuman` (local `human`) or the new `keptHigher`; result view, preview text and i18n de+en extended.

Seed with proposals (0.19.17, maintainer decision 2026-12-07): `checks.csv` and `links.csv` get a `Status` column (`confirmed` | `proposed`) and export proposed rows too; `CompositionSeed.Plan` imports per key (a proposal never replaces or touches a confirmed set, a written confirmed set discards the local proposal; counts `proposalsInserted`, `proposalsKept`, `keptLocalProposal`, `skippedProposal`); old files without `Status` read as `confirmed`; see [04-seed.md](04-seed.md) and [02-decisions.md](02-decisions.md).

Prompt v2 (0.19.19): composition prompts tightened after the first gemma4:31b run, validator unchanged, see [06-ai-mode.md](06-ai-mode.md).

### Review UX follow-up (0.19.18)

- Run report (`pages/CompositionRunReport.tsx`, moved out of `VocabAgentRunCard`): collapsible `<details open>`, word filter, table with fixed height (`max-h-96`), own scrollbar and sticky header; memoized rows.
- Word filter (`lib/composition/wordFilter.ts`, client side): Greek/Hebrew without accents or points (`foldGrammar` + final letters), transliteration, gloss, Strong's key (`g619`, `G0619`, letter variants). In "Vorschläge prüfen" it filters the loaded page (50 rows), not the whole proposal list.
- "Vorschläge prüfen": icon buttons (pen, bin, check; shared `Icon`); "Bearbeiten" no longer navigates to the Strong's page but opens `CompositionReviewDialog` inside the row (info left, `CompositionEditor` right, "Übernehmen" / "Verwerfen" in the footer); a confirm, reject or save there updates only that row.
- New read endpoint `GET api/maintainer/composition/entries/{strongs}/lexicon` (`CompositionReviewService.GetLexiconTextAsync`): STEP lexicon text (cleaned, max 3000 characters) and the `StrongsDictionary` row of the base number (derivation, definition, KJV); 404 when neither exists. Bruno `Maintainer/CompositionLexiconText.bru`.

### Review of 0034.1-0034.14f (2026-12-06, 0.19.15)

Opus review of `3787ce7..b4cda96` against the design files and decisions; 0034.15 (first real AI run) is open on purpose.
- **Fixed:** an AI run with "Geprüfte erneut prüfen" could overwrite a `proposed` `vocab` set (the sync proposes one where vocab and text-parse disagree), against `vocab` > proposed `ai`. `CompositionBatchOrder.IsSelectable` now keeps entries with a proposal of another source than `ai` out of the selection (no tokens spent on them), and the writer guard `SelectBlocked` in `CompositionRunRepository` refuses them too (counted as skipped). Test `BatchOrder_IncludeChecked_KeepsVocabProposalsOut`.
- **Deviations kept (already written down per row):** the vocab sync route is `composition/vocab-sync`, not `composition/from-vocab` (08-api.md); the vocab sync leaves an open AI proposal in place ("proposal pending") rather than replacing it with a vocab proposal; the write-back conflicts are no data-quality check; no `replaceHuman` button in the UI.
- **Known, not fixed:** the writers read the stored sets and then write in read-committed transactions without a lock on keys that have no row yet; a human save racing a text re-parse or vocab sync on the same key makes the job fail on the PK (no data is lost or overwritten), a human save racing an AI write can leave an AI proposal beside the new human set (visible in the review list, confirm is refused over `human`).
- **Not verified here:** every `*DatabaseTests` of the roadmap (DNS of the test DB host), the C# runners and endpoints against Postgres, the dictionary import on the dev DB (0034.5 "Done when"), the browser flows of 0034.9f/0034.14f against real data.

### 0034.13f done (2026-12-06): review list and inline editor on the Strong's page (0.19.14)

Per the approved click dummy. Shared components (registered in `Components.md`): `CompositionPartList` (the former page-local list of `StrongsStatsHeader`, variants `list` / `inline`), `CompositionProposal` (`memo`, variants `panel` / `row`, keeps its own busy / taken / discarded / error state), `CompositionEditor` (internal `memo` `CompositionPartRow`), `StrongsKeyPicker`; page-local `CompositionReviewList` (with `RunSelect`, `BulkConfirm`) at the end of the tab "Wortbildung". `lib/composition/reviewApi.ts` (types of `CompositionReviewContracts.cs`, API, hooks), `lib/composition/review.ts` (kinds per language, prefix table, draft, client rules, PUT body), i18n `composition.*` and `maintainer.composition.review.*` (de + en), fixtures `test/fixtures/composition.ts`.

Decisions and deviations:
1. **Strong's page**: Admin/Maintainer load `GET composition/entries/{strongs}`; open proposal as panel above the list (KI, Sicherheit, Lauf, note, hint "noch nicht öffentlich" / "ersetzt"), "Bearbeiten" button in the section head. Signed out and other roles: no request, no button, no proposal. Saving a manual set discards the open proposal (server rule, hint text in the editor). A base key the lexicon only knows with a letter (`H1254` vs `H1254A`) answers 404: the section then says so and links the variants.
2. **Editor**: outcome as `Select` (not radios, as the row asked), parts with kind (by language), "Eintrag" / "nur Form" only where a form is allowed (Greek prefix from the closed table `ἀ- δυσ- ἀρχι- ἡμι- νη- ἀμφί-`, Hebrew/Aramaic root letters), "wahrscheinlich", ↑ ↓ ✕, add. Client rules before saving (entry or form missing, form not allowed, root letters, self part, one stem, stem last); everything else (preposition table, language, cycle) comes from the server and is shown in the same alert (English validator text).
3. **Picker**: the data-quality original search (`quality/original/search`, maintainer only) gives base keys without the STEP letter; every pick is therefore resolved through `GET composition/entries/{key}` (404 = "nicht im Lexikon, mit Buchstaben angeben"), and a typed full key (`H1254A`) is offered as its own entry. `LemmaBulkEdit` has no Strong's search to pull out.
4. **Review list**: filters language, run (composition runs of `useAgentRuns`), confidence (only `high` exists) and state (new / replaces confirmed: client side on the loaded page, the API has no such filter); the API order (by key) is kept within the confidence level. Confirm / reject call the API per row and do not refetch the list, so only that row re-renders and taken rows stay dimmed until "Neu laden", a filter or page change. "Bearbeiten" opens the Strong's page with router state `{ compositionEdit: true }` (editor opened from the proposal). A 409 (human set) or 400 (cycle) shows its message in the row; "Menschliche Fassung ersetzen" (`replaceHuman`) has no button yet.
5. **Bulk** "Alle sicheren übernehmen" is enabled only with a chosen run, asks in a `Dialog`, sends `{runId, confidence: "high"}`, shows "n übernommen, m übersprungen" and reloads the list; the count in the button is shown only while the list shows exactly that run (no language or state filter).
6. No toasts on the Strong's page or in the list (inline states instead; the header tests render without `ToastProvider`).
Tests: `review.test.ts` (5), `CompositionEditor.test.tsx` (6, incl. render count of the part rows), `StrongsStatsHeader.composition.test.tsx` (5: signed out, reader role, panel + confirm, editor from proposal + cycle message, save from the pencil), `CompositionReviewList.test.tsx` (5, incl. render count: confirming one row renders only that row, bulk dialog needs a run). `bun run check` green (195 files, 1613 tests). Checked in the browser with a mocked API (no DB rows written): panel, editor with the cycle message, review list with one confirmed row dimmed.

### 0034.14f done (2026-12-06): coverage tiles, "Text neu auswerten", Importe card, data quality group (0.19.13)

Frontend of 0034.14, page-local like the other cards, no new shared component, no new dependency:
- `CompositionCoverage` (tab "Wortbildung", top): per language `ProgressBar` "geprüft" (links + primitive + foreign + unknown of the lexicon) and four `StatTile`s: bestätigt (links), vorgeschlagen, ohne Daten (primitive + foreign + unknown, sub line with the three parts), ungeprüft; sum line "Summe = Lexikon" with the confirmed rows per source; note for `checkKeysOutsideLexicon`. `lib/composition/coverageApi.ts`; the language block is a `memo` (no interactive state, no render-count test).
- `CompositionParseCard`: "Vorschau" (`POST composition/parse {dryRun:true}`) shows the diff panel (tiles neu / geändert / entfallen / unverändert / behalten, capped key lists with links to the Strong's page, Abweichungen, skip examples); "Übernehmen" is enabled only after a preview with changes, runs `{dryRun:false}` and refreshes the coverage query. Job state, 409 and failure messages as the vocab cards. `lib/composition/parseApi.ts`. The API gives key lists, not a before/after table (decision 2 of 0034.14), so the panel shows keys, not "vorher -> nachher".
- Importe: local card `CompositionSeedCard` in `SeedImportsPage.tsx` (preview counts neu / geändert / unverändert / manuell behalten / Schlüssel nicht im Lexikon from `GET composition/seed/import/preview`, "Wortbildung importieren", "Wortbildung exportieren"; reports in the page's job panel through `SeedJobResultView`, new counts `checks`, `keptHuman`, `unknownKeys`). `lib/composition/seedApi.ts`; `SeedOperation` and `SeedJob.kind` know the composition values.
- Data quality: `checkGroup("W...")` is the new group `composition` ("Wortbildung"), titles and help (what / fix) for W1-W4, group help text, de + en.
- Tests: `CompositionCoverage.test.tsx` (sum of the four tiles = lexicon, outside-lexicon note, error), `CompositionParseCard.test.tsx` (preview -> diff -> apply, nothing to write, running, failed and 409), `SeedImportsPage.composition.test.tsx`, `DataQualityPage.composition.test.tsx`, `checks.test.ts`. Full suite 191 files green; `check:components` and lint fail only on the files of 0034.13f (missing Components.md entries, a `role="group"` hint in `CompositionProposal`).
- Not checked in the browser against real data: the API cannot start here (no DB password); the web container was rebuilt, the pages follow the existing cards.

### 0034.14 done, backend only (2026-12-06): coverage, seed jobs, re-parse job, data quality "Wortbildung" (0.19.12; 0034.14f waits)

Endpoints (Admin/Maintainer, `Endpoints/Maintainer/`, Bruno `Composition{Status,Parse,ParseStatus,SeedExport,SeedImportPreview,SeedImport}.bru`):
`GET composition/status` (`CompositionCoverage`), `POST composition/parse` {dryRun} + `GET composition/parse` (`CompositionParse`, job on `SeedJobRunner`, operation `compositionParse`, wraps `StrongsCompositionRunner.RunAsync(dryRun)`),
`POST composition/seed/export`, `POST composition/seed/import`, `GET composition/seed/import/preview` (`CompositionSeed`, as the LXX trio over `CompositionSeedService`; operations `compositionSeedExport`/`compositionSeedImport`, poll `GET maintainer/seed/status`).
Code: contracts `Domain.WebApi/Maintainer/CompositionCoverageContracts.cs`; pure `Application/Features/Composition/Coverage/CompositionCoverageBuilder`; `Infrastructure/Composition/CompositionCoverageRepository` (3 statements, static method for tests); pure `Seeding/Derived/StrongsCompositionStepReport` (job report of the parse); `Endpoints/DataQuality/DqCompositionChecks` (codes `W1`-`W4`, registered in `DqChecks.Codes` before the role checks, count and findings dispatch in `DqCheckRepository`).

Decisions and deviations:
1. **Coverage states are disjoint** per lexicon entry and add up to `lexicon`: confirmed outcome `links` / `primitive` / `foreign` / `unknown`, else `proposed` (no confirmed check, open proposal), else `unchecked` (UI "ohne Daten" = primitive + foreign + unknown). `openProposals` (also entries with a confirmed check) is extra and not in the sum; `sources` = confirmed and proposed check rows per source (all four always listed); `checkKeysOutsideLexicon` counts check rows without a lexicon entry. Language comes from the lexicon `LanguageId` (2 Greek, 0 Hebrew, 1 Aramaic), response order greek, hebrew, aramaic.
2. **Preview/diff of the parse** = the diff to the stored `text-parse` rows (as 0034.7, no `parse-report.tsv`): counts `added/changed/removed/unchanged/protected`, `pairsAdded/pairsRemoved/pairsPresent/pairsUnmapped`, builder counts `kind:*`, `outcome:*`, `origin:*`, `skip:*`, `disagreements`, lists (capped 200, total kept) of the keys per bucket, disagreements and up to 5 skipped examples per reason. A run with an empty lexicon or dictionary fails the job with the runner's message.
3. **Not built here**: `from-vocab` and `to-vocab` exist since 0034.10/0034.11 under `vocab-sync` and `to-vocab`; runs/estimate/report since 0034.9; the data-quality entry "open write-back conflicts with vocab roots" (needs the C# comparer, the write-back preview already lists them). A self link cannot exist (CHECK), the cycle check finds it anyway as a loop of length 1.
4. **Data quality (all errors, live SQL, no facets)**: W1 drift (confirmed or proposed check `links` without links of the same status; links without a check row of the same status or whose check says another outcome), W2 component in another language than the word (only `borrowedFrom` may cross), W3 confirmed cycle (recursive CTE over confirmed links, starts only at keys that are a component somewhere, `UNION` ends on loops; one row per key on a cycle), W4 key not in the lexicon (check row, link parent, link component). Frontend (group tile, titles, help texts, `checkGroup` for the letter W; it falls back to "mapping" now) is left to 0034.14f.
5. **Seed round trip**: the endpoints are thin wrappers over `CompositionSeedService`, whose export/import and the round trip (identical data, second import 0 rows, human kept) are covered by `CompositionSeedDatabaseTests` from 0034.4 (not runnable here, DNS).
Measured on the dev DB (rolled back; tables empty, hand-made rows plus 8,984 synthetic confirmed links): coverage statement 9 ms (two hash joins over the lexicon, as in 0034.1: about 24 ms with 18k check rows), cycle check 9 ms, key-missing check in the same range. Hand data in a rolled-back transaction: W1 listed a "links" check without links, links without a check and links under a primitive check; W2 a Greek word with an H component; W3 both keys of G0100 -> G0101 -> G0100; W4 a check key, a parent and a component missing in the lexicon. Coverage with a confirmed human set, a text-parse primitive and an AI proposal summed to the lexicon size in all three languages (11,035 / 11,013 / 669).
Tests: `CompositionCoverageBuilderTests` (4), `StrongsCompositionStepReportTests` (4), `VersionSyncTests`; `DqCompositionChecksDatabaseTests` (2) and `CompositionCoverageDatabaseTests` (1) are written but cannot run here (DNS).

### 0034.13 done, backend only (2026-12-06): review and edit endpoints (0.19.11; 0034.13f waits for the click dummy)

Pure and service, `Application/Features/Composition/Review/`: `CompositionCycleCheck` (chain `A -> B -> A` with the path for the message), `CompositionReviewMapper`, `CompositionReviewService` over `ICompositionReviewRepository` (fakes in the tests). Infrastructure `Composition/CompositionReviewRepository` (Dapper, static methods on a connection and transaction like `StrongsCompositionRepository`; confirm and save run in one transaction). Contracts `Domain.WebApi/Maintainer/CompositionReviewContracts.cs`. Endpoints under `Endpoints/Maintainer/CompositionReview/` (Admin/Maintainer): `GET composition/entries/{strongs}`, `PUT composition/entries/{strongs}`, `GET composition/proposals`, `POST composition/proposals/confirm`, `POST composition/proposals/reject`; Bruno files `Composition*.bru`.

Decisions and deviations:
1. **PUT** runs the same `CompositionAnswerValidator` as the AI (kinds, language, closed prefix table, stem last, no self part), but a human is not held to the package candidates and needs no note (the validator sees a placeholder, the stored note stays empty). It writes source `human`, the user, `confirmed` at once, replaces the confirmed set of any source and **discards a proposal of the key** (the human decided; it also keeps "proposal beside a human set" from arising). Max 10 parts.
2. **Confirm** moves the proposal over the confirmed set (links by `UPDATE ... Status`, check likewise, after deleting the confirmed rows; check rows locked `FOR UPDATE`). The confirmed row keeps source `ai` and the run id; `UserId` becomes the reviewer (no audit table: the roadmap asks for none, links and checks carry `UserId`/`UpdatedAt`, the run holds the history of the proposal). **Over a `human` set it is refused** (409, message names `replaceHuman`); `replaceHuman: true` is explicit and allowed only with exactly one key; a bulk never replaces a human set (skipped with reason).
3. **Cycle check** on PUT and on every confirm (against today's confirmed sets, recursive CTE from the new components, `UNION` so it ends on a loop); refused with `Cycle: G0094 -> G1342 -> G0094. A component chain must never lead back to the word itself.` (400).
4. **Confidence**: the check row stores none and low answers are never written (flagged in the run report), so every proposal is `high`. The `confidence` filter and the bulk accept only `high`; the bulk needs `runId` + `confidence: high` and is therefore every proposal of the run that passes the human and cycle checks.
5. **Responses**: one key that cannot be confirmed or rejected answers 404/409/400; several keys or a bulk answer 200 `{done, skipped[{key, reason}], entries}` (entries = new state of each done entry for a key list, empty for the run bulk). Confirm and reject are one transaction per key, not one for the whole bulk (a skipped key must not undo the others).
6. Not in this row: coverage `status`, parse, seed and data-quality endpoints (0034.14).
Tests: `CompositionReviewTests` (21, fake repository: cycle rule, editor rules, human set protected from selection and validator, confirm, human refusal and `replaceHuman`, cycle on confirm, bulk, reject, list, entry read), `CompositionReviewValidatorTests` (22, WebApi), `CompositionReviewDatabaseTests` (7, cannot run here: DNS). The SQL was run by hand in a rolled-back transaction on the dev DB (lexicon read, recursive graph, count and filter, lock, confirm moves G0094 so the check is `confirmed`/`ai` with both parts, reject keeps a confirmed human row). The text re-parse protection is `StrongsCompositionMerge` (tests with source `human` exist), the AI protection `CompositionBatchOrder` and the validator (tested again in `CompositionReviewTests`).

### 0034.11 and 0034.11f done (2026-12-06): composition to vocab roots, preview, apply, result list (0.19.10)

Pure, `Application/Features/Composition/Sync/CompositionVocabWriteBackLogic.cs`: `CompositionVocabTranslator` (confirmed set -> vocab root shape or skip reason), `CompositionVocabComparer` (shape + existing root -> insert / replace / unchanged / conflict, origin of a write).
Infrastructure `Composition/CompositionVocabWriteBack` (static `RunAsync(connection, transaction, dryRun, userId, ...)` for tests, instance `RunAsync(dryRun, userId, progress, token)` with its own transaction; `SeedStepReport` kind `composition`, action `vocabWriteBack` / `vocabWriteBackPreview`).
The write is the maintainer edit path: `VocabRootEditor.WriteRootAsync` (extracted from `SetEntryRootAsync`, which now calls it with origin `manual`) + `ResolveRootAsync`: `VocabRootAnswerValidator` rules, root row created like the editor, `VocabEntryChanges` row kind `root` with before/after and the signed-in user, no `ContentVersion` bump.
Endpoints `POST api/maintainer/composition/to-vocab` (body `{dryRun}`, 202 + job on `SeedJobRunner`, 409 while another seed/vocab job runs) and `GET .../to-vocab` (job state); SeedDb verb `composition-to-vocab [--dry-run] [--examples N]` (no user on the change rows). Frontend: `CompositionVocabWriteBackCard` (buttons "Vorschau" and "Übernehmen", counts, tables with key link to the Strong's page, word link to `/edit/vocab/{id}`, root before -> after, action, reason) in the tab "Wortbildung", `lib/composition/writeBackApi.ts`, i18n de + en.

Decisions and deviations:
1. **Compare table as in 07-vocab.md**: no root -> insert (origin: human `manual`, ai `agent`, text-parse `prefill`); same prefix keys and root key -> unchanged (whatever the origins, never overwrites a correct root; a Hebrew root row without key and the same consonants counts as the same); differs and root `manual` -> conflict, also for a `human` set; differs and `human` set -> replace (written as `manual`); differs and any other source -> conflict. A `vocab` set is never written back (counted `fromVocab`).
2. **Only the main key of an active vocab entry** (most occurrences, then lowest key, as the view `VocabEntryRoots` and the editor) is written, because only it has a root row. Sets of variant keys are skipped (reason "not the main key"), sets of keys without an active vocab entry are only counted (`noVocabEntry`).
3. **Precision over coverage, stricter than the doc**: hedged sets, a prefix that is not one of the 17 prepositions (also εὐ-, G2095, which the vocab validator does not know), `compoundPart`/`borrowedFrom`/`variantOf`, foreign and unknown outcomes are skipped with a reason. Every insert/replace additionally passes `VocabRootAnswerValidator` (as a maintainer edit): a root that does not plausibly form the word (a `derivedFrom` of a word with another stem, for example) is skipped as "vocab root rules: ..." and listed, never written. Primitive: Greek = own root; Hebrew/Aramaic only a verb (a primitive noun has no root row, skipped "not a verb"), and the lemma consonants must match the verb key.
4. **Result format**: the report lists `inserted`, `replaced`, `conflicts`, `skippedRows` hold one JSON row per item (key, entryId, word, action, source, before, after, reason; capped at 200 per list, total in `total`); counts `candidates`, `inserted`, `replaced`, `unchanged`, `conflicts`, `skipped`, `fromVocab`, `noVocabEntry`, `skip:<reason>`. The card does not use `SeedJobResultView` (it would print the JSON).
5. **Preview limits**: a dry run does not resolve the root row, so it cannot see the one write refusal that needs it (a Hebrew root given only as letters that several vocab roots share: "pick one in the editor"); apply lists that key as skipped. "Übernehmen" is enabled only while the last job is a preview with writes.
6. Written conflicts are not stored: they reappear in every preview until one side is changed (no extra table). A data-quality entry for open conflicts is left to the "Wortbildung" data-quality group (08-api.md), not part of this row.
Measured on the dev DB (2026-12-06, composition tables empty, the runner has not run there, so counts of sets to write back are not measurable): 13,488 main keys of active vocab entries, 2,763 with a root row (2,537 prefill, 226 agent, 0 manual), 10,725 without (the upper bound of inserts). The insert SQL (root row, `VocabStrongsRoots` upsert, `VocabEntryChanges` kind `root`, view `VocabEntryRoots`) was run by hand in a rolled-back transaction on G2424G (view shows origin `prefill`, `IsSimple`).
Tests: `CompositionVocabWriteBackTests` (40: every row of the compare table, translation per case), `CompositionVocabWriteBackCard.test.tsx` (3); `CompositionVocabWriteBackDatabaseTests` (dry run writes nothing, insert as manual, second run writes 0, manual root untouched, human replaces prefill, ai set only a conflict, vocab set not written back) is written but cannot run here (DNS).

### 0034.10 and 0034.10f done (2026-12-06): vocab roots to composition, priority, root siblings, button (0.19.9)

Pure, `Application/Features/Composition/Sync/`: `VocabCompositionTranslator` (vocab root row -> plan or skip reason), `VocabCompositionDecider` (plan + stored confirmed/proposed set -> insert / replace / propose / unchanged / skip). `Agent/CompositionPriority` (+ `CompositionSiblings`).
Infrastructure `Composition/VocabCompositionSync` (static `RunAsync(connection, transaction, dryRun, ...)` for tests, instance `RunAsync(dryRun, progress, token)` with its own transaction; `SeedStepReport` kind `composition`, action `vocabSync` / `vocabSyncPreview`).
Endpoints `POST api/maintainer/composition/vocab-sync` (body `{dryRun}`, 202 + job on `SeedJobRunner`, 409 while another seed/vocab job runs) and `GET .../vocab-sync` (job state); SeedDb verb `composition-from-vocab [--dry-run] [--examples N]`;
the vocab seed import calls the sync after the root sync (report counts `compositionWritten`, `compositionProposed`). Frontend: `CompositionVocabSyncCard` (buttons "Vorschau" and "Aus Vokabelwurzeln übernehmen", job state, result through `SeedJobResultView`) at the top of the tab "Wortbildung", `lib/composition/vocabSyncApi.ts`, i18n de + en.
`CompositionRunRepository`: `Priority` of the order seam and `CompositionInput.Siblings` are filled now.

Decisions and deviations:
1. **Rules as in 07-vocab.md section 1**, made strict where the table was open: Greek prefixes -> `prefix` per key + `stem`; Greek without prefix and other root -> `derivedFrom`; Hebrew/Aramaic other root -> `root` (an Aramaic word may point at a Hebrew key), root letters only without a key (2-4 consonants). Prefix text without keys, a root without key (Greek), keys outside the lexicon, a prefix that is not one of the 17 prepositions or G2095, a root of another language: no row (reported with the reason).
2. **Own root = `primitive` only for reviewed roots** (`prefill`/`manual`). A root of the AI (`agent`) that equals the word is NOT written (reason "root of the AI is the word itself"): it means "no derivation found", not "primitive", and a proposed check row would also keep the entry out of the AI run. Other `agent` rows become `proposed` (as the doc says).
3. **Text-parse conflicts:** same set -> nothing written (the source label stays `text-parse`, no churn); text-parse `unknown` -> replaced by the confirmed vocab set; different set -> the vocab set is written as `proposed` and listed under "Abweichung zur Text-Auswertung" (`disagreements`). A `primitive` plan is never proposed against a text-parse set that has links (nothing written, reason "the text parse says something other than primitive").
4. **Never touched:** `human` and confirmed `ai` sets; a proposed set of another source (e.g. an AI proposal waiting for review) is not replaced (skip "proposal pending"); a confirmed `vocab` set is replaced only by a changed confirmed plan, a proposed plan leaves it. Deletes carry source guards in SQL (`text-parse`/`vocab` only). Confirmed writes check cycles against the confirmed sets (`CompositionValidationContext.Reaches`, now with `SetConfirmed` for the sets of the same run).
5. **Variants:** other keys of the same vocab entry get the same set when the normalized lexicon spelling equals the main key's (a variant of an own-root main key is `primitive` too). A key with a root row of its own wins over a variant.
6. **Stale vocab rows** (vocab set whose key has no translation any more) are kept and only counted (`stale`); a maintainer decides. No set is deleted by the sync except the vocab/text-parse set it replaces.
7. **Priority** (07-vocab.md, "Priority") is computed per run in `CompositionRunRepository.LoadAsync` from one SQL (`FrequencyRank` of the key's active vocab entry, else `StatsStrongs.Occurrences`) and mapped by the pure `CompositionPriority.Of` (tier 1 = rank, tier 2 = 1e9 + (1e8 - occurrences), rest null), not in SQL as the doc sketched. Ranks of runs made before this row would shift (none exist). The rank of a run range now counts in this order.
8. **Siblings:** only for keys with a vocab root row (the family = other keys with the same `VocabRootId` plus the root's own key); up to 8, most frequent first (priority), each with the words of its confirmed parts (`σύν + μαρτυρέω`; no text for `primitive`/non-links).
9. Preview and apply are the same job with `dryRun`; the result counts: `candidates`, `inserted`, `replaced`, `proposed`, `unchanged`, `skipped`, `disagreements`, `primitive`, `stale`, `skip:<reason>`; lists `disagreements`, `skippedRows` (capped at 200).
Measured on the dev DB (2026-12-06, composition tables empty there, so no text-parse set exists to disagree with): 3,334 candidate keys (2,763 main + 571 variants); the sync would write 1,030 confirmed Greek prefix + stem sets (1,025 main + 5 variants), 2,034 confirmed `primitive` checks (2,033 Hebrew own-root verbs and variants + 1 Greek), 5 proposed sets (agent roots with prefixes), and skip 265 (221 main + 44 variant) Greek roots of the AI that equal the word.
Tests: `VocabCompositionSyncTests` (26: translation per case, decision table, priority, run order, siblings, text), `CompositionVocabSyncCard.test.tsx` (3); `VocabCompositionSyncDatabaseTests` (dry run writes nothing, second run writes 0, human set kept, text-parse unknown replaced, disagreement proposed) is written but cannot run here (DNS). SQL (roots, priority, family, write and delete statements) checked by hand on the dev DB in rolled-back transactions.

### 0034.9 and 0034.9f done (2026-12-06): composition run, executor, endpoints, worker, tab "Wortbildung" (0.19.8)

Backend (`Infrastructure/Composition/`): `CompositionRunRepository` (selection data, per-batch inputs, `WriteProposalAsync`, run items, report), `CompositionRunService` (estimate/start, run row `AgentModes.Composition`:
`BibleBookId` = lexicon language id, From/ToRefId = rank range, `IncludeConfirmed` = "Geprüfte erneut prüfen", `BatchSize`, caps), `CompositionRunExecutor` (loop as vocab-root: cap check before a batch, key check, one retry
of rejected rows with the problem, `flagged`/`rejected` run items, usage and cost per call, resume re-selects within the run's rank range and skips keys the run already proposed). Pure, in `Application/Features/Composition/Agent/`:
`CompositionInputBuilder` (+ `CompositionLexiconIndex`, `CompositionProperName`), `CompositionBatchOrder.Rank/Select`. Endpoints `POST api/maintainer/composition/runs/estimate`, `POST .../runs`, `GET .../runs/{runId}/report`
(status/list/cancel/resume are the existing agent-run routes); `AgentRunManager` dispatches `composition`; AgentWorker: `estimate|run --mode composition --lang ... [--from-rank --to-rank --limit --batch-size --include-checked]`,
and `resume` (and every run) now picks the executor by the run's mode (vocab-form, vocab-root, composition, else verse runs). Frontend: `VocabAgentRunCard kind="composition"` (language select, ranks, batch size, profile/model,
switch "Geprüfte erneut prüfen", estimate, start, run status, report with links to `/bible/strongs/{key}`), `CompositionSection` = tab "Wortbildung" (`composition` in `MaintainerPage`), `lib/composition/runApi.ts`, i18n de + en.
Writes only `proposed` rows (Source `ai`, run id); never a confirmed row; blocked by a `human` row, and without the option by any check row that appeared since the selection.

Decisions and deviations:
1. **Rank** = 1-based position among ALL non-proper-name entries of the language in run order (priority, then key), independent of check state, so a rank range and a resumed run keep their meaning. Until 0034.10 fills `Priority` the order is the key (seam: `CompositionBatchOrder` comparer, `CompositionSelectable.Priority` is set to null in `CompositionRunRepository.LoadAsync`, TODO 0034.10).
2. **Proper names** (`CompositionProperName`): STEP codes `N:N|A-[MF]?-[PLT]G?` (persons, places, tribes) and `G:N-PRI`; 3,677 of 22,717 lexicon rows on the dev DB.
3. **Builder skip detail not mapped.** `StrongsCompositionBuilder` lives in `Seeding`, which references Infrastructure, so the executor cannot call it. Instead `CompositionInputBuilder` maps the derivation text itself: a Strong's number with one STEP row becomes its key and a
   `strongs-number` candidate; a number with several rows (`G3624` = `G3624G`/`G3624H`) becomes a `CompositionAmbiguity` (`parse.reason = ambiguous`) and is never guessed; unknown numbers stay as written. The text parse's `unparsed/partial/open` phrase and detail
   are NOT sent (`Parse` is only set for ambiguities). Candidates in order: derivation numbers, vocab root/prefix keys/parent root (`vocab-root`, `vocab-parent`, from `VocabStrongsRoots`/`VocabRoots`), Greek prepositions the word starts with, up to four spelling parts (>= 3 letters).
4. **Root siblings left as a seam for 0034.10:** `CompositionInput.Siblings` stays null (needs the confirmed composition text of the family, which is 0034.10's sync).
5. `Dropped` also covers a write that was skipped because the entry changed after the selection; the status note counts these as "skipped".
6. Estimate tokens use the real package JSON per batch (candidates and lexicon text included), output 60 tokens per entry, `AgentRunBudget.RetryMargin` as the other modes.
7. No `Components.md` entry: nothing under `components/` is new (page-level card extended, `CompositionSection` is a page section like `VocabJobsSection`).
Tests: `CompositionRunInputTests` (27: proper names, rank/select, input builder), `CompositionRunStaticTests` (18), `CompositionRunValidatorTests` (15), `CompositionSection.test.tsx` (3: estimate then start, language + option body, empty selection) and `MaintainerPage` tab list;
`CompositionRunDatabaseTests` (writer rules, stub-model executor with retry/flag/cap) are written but cannot run here (DNS, like all DB tests). SQL checked by hand on the dev DB in a rolled-back transaction (selects, the write path, the block rule).
No real model call was made.

### 0034.8 done (2026-12-06): pure package, validator, prompts, batch order (0.19.7)

`Application/Features/Composition/Agent/`: `CompositionPackage` (JSON `{"lang","entries":[{key, word, translit, gloss, pos, lexicon (tags stripped, 600 chars), derivation, def, parse{reason,phrase,detail},
ambiguous[{ref,candidates[key,word,gloss,extra]}], siblings (max 8), candidates (max 12, deduped, without the entry and the ambiguity rows), existing, problem}]}`, objects instead of the tuple rows of the
vocab modes because of the nested fields), `CompositionPrompt.UserMessage`, `CompositionAnswerValidator` + `CompositionAnswerParser` (answer `{"answers":[{key,outcome,confidence,parts[{kind,key|form,position,hedged}],note}]}`),
`CompositionBatchOrder` (selection: language, no proper name, no check row of either status; `includeChecked` admits rows without a `human` one; order seam `IComparer`, default priority then key, 0034.10 fills `Priority`).
Prompts `assets/agent-prompts/composition-greek-v2.md` / `composition-hebrew-v2.md` (v2 from 0.19.19; v1 kept) (`AgentPromptProvider.CompositionPrefix`, `AgentAnswerSchema.CompositionJson`). 52 tests in `CompositionAgentTests` (one per rule, parser, package, prompts, batch order).
Verdicts as in vocab-root: `Accept` / `Dropped` / `Rejected` (retry, then run report) / `Flagged` (not written). Rejected: invented/malformed/own key, outcome without parts or links without parts or evidence note, kind not for the language (Greek `root`, Hebrew `stem`),
form outside the closed prefix table (`ἀ- δυσ- ἀρχι- ἡμι- νη- ἀμφί-`) or not 2-4 Hebrew consonants, prefix key not a preposition or G2095, stem not last / twice, wrong positions, language mismatch (Aramaic -> Hebrew allowed for `root`,
cross-language only for `borrowedFrom`), cycle with confirmed links, note over 300 characters. Flagged: `low`, key outside the package candidates, contradiction of a confirmed set. Dropped: human set, answer equal to the confirmed set, `unknown` over a confirmed set.
Deviations: (1) the answer is keyed by entry `key` (no local ids `e1`). (2) A key outside the candidates the package sent is flagged, not rejected (the lexicon check rejects invented keys). (3) No repository method was needed: the package takes plain inputs,
the executor (0034.9) maps `StrongsCompositionBuilder` skips (reason/detail, ambiguity candidates) and the vocab roots into `CompositionInput`. (4) The package has no `existing` column unless the run option "Geprüfte erneut prüfen" supplies it. DB-bound tests were not run (DNS).

### 0034.7f done (2026-12-06): the "Gebildet aus" list (0.19.6)

- `StrongsStatsHeader`: for `compositionState: "links"` a page-local `ComposedOfList` / `ComposedOfRow` (`<ol>` sorted by
  `position`): kind label (`composedOf.kind.*`, de + en), "wahrscheinlich {{kind}}" / "probably {{kind}}" when `hedged`,
  `StatusBadge` "KI" / "AI" (tone `info`) for `source: "ai"`, Strong's number + lemma as a link to `/bible/strongs/{key}`
  (lemma in `font-original` with `lang`; G = Greek, H = Hebrew/Aramaic as the word), transliteration, gloss (`lang="en"`)
  and the count line `composedOf.count`; a form-only part (ἀ-) shows kind + form, no link, no count line. Phone: count on
  its own line; from `@3xl` right-aligned in the row.
- Deviation: the draft's `LemmaRow` was not built as a shared component (it was to be proposed in chat first and the
  row has no interactive state); the row lives page-local in `StrongsStatsHeader.tsx`, `Components.md` describes it in
  the `StrongsStatsHeader` entry. No render-count test (no interactive state). Can become `LemmaRow` when the lemma
  page lists need it.
- Tests: fixture `fixtureComposedOf` (out of order, hedged AI root, form-only part); position order, links, form-only,
  hedged + KI badge, all seven kinds in de and en with the English count line.
- Visual check: desktop and 375 px in the built-in browser with a mocked summary response (G1521 εἰς · ἄγω, a form-only
  ἀ- and a hedged AI γένος), since the API cannot run locally without the DB password; rows briefly inserted in the dev
  DB were deleted again (tables empty).

### 0034.7 done (2026-12-06): `StrongsCompositionRunner`, step `strongs-composition` (0.19.5, backend only)

`Seeding/Derived/StrongsCompositionRunner` (reads `StepStrongsLexicon` incl. `StrongsKey` and `StrongsDictionary`, runs the builder, applies in ONE transaction) and the pure
`StrongsCompositionMerge` (diff/merge, tested with fakes in `StrongsCompositionMergeTests`, 10 cases). Rules: only confirmed `text-parse` rows are deleted and rewritten (the DELETEs
carry `Source = 'text-parse'`); a key with a confirmed set of another source (human, ai, vocab: check or links) is never written or removed (`ProtectedKeys`); proposed rows are not read; a key is
touched only when its set differs, so a second run reports 0 changes. `RunAsync(dryRun)` returns `StrongsCompositionRunResult` (diff with added/changed/removed/protected keys, pair counts, builder
report, `SkippedExamples(n)`) and writes nothing. SeedDb verb `strongs-composition [--dry-run] [--examples N]` logs the diff, counts by origin/kind/outcome/skip reason and skipped examples.
Catalog step `strongs-composition` (derived, requires `step-lexicon`, `strongs-dictionary`, `composition-seed`, rerunnable, placed after `composition-seed` so a seeded `human` set exists before the parse); the catalog has 27 steps.
Frontend setup page: type, test server, i18n de/en; the rerun button is now generic ("Neu berechnen" / "Recalculate"). Version 0.19.5.
**Pairs:** the runner writes the builder's Greek-Hebrew pairs to `StrongsGreekHebrewLinks` (source `strongs-dict`, `ON CONFLICT DO NOTHING`): a pair `strongs-links` already holds keeps its source; stale `strongs-dict`
rows are deleted. Order chosen: `strongs-links` first (in the catalog), but both orders work: `StrongsLinkRunner` now deletes only `Source <> 'strongs-dict'` and upserts (the text source wins on a clash). `strongs-links`
therefore needs no new Requires.
**Verified on the dev DB** (`postgres-test-db`, rolled back): the dictionary files parsed by `StrongsDictionaryParser` and loaded with `\copy` (14,197 rows), the runner's SELECTs return the lexicon (22,717) and
dictionary rows, the builder output as the runner's INSERTs (9,725 keys with a result: 9,725 checks, 9,277 links, 110 pairs, 0 unmapped, same as 0034.6) went in, the DELETEs over all keys removed only the
`text-parse` rows and left a `human` and an `ai` confirmed set and a proposed `ai` row, the `strongs-links` delete/upsert behaves as described. The C# runner itself (Dapper mapping) and the DB test
`StrongsCompositionRunnerDatabaseTests` (dry run writes nothing, second run 0 changes, human and ai survive) could **not** run here (DNS error of the test DB host, as for the other `*DatabaseTests`).
Deviations: (1) verb name `strongs-composition` (as requested) instead of `composition-parse`; no `temp/composition/parse-report.tsv`; the "diff to the previous run" is the diff to the stored rows. (2) The endpoint
`api/maintainer/composition/parse` (`dryRun`) is **not** built: it belongs to the maintainer API rows (08-api.md, 0034.14), the service method `RunAsync(dryRun)` is ready for it. (3) `strongs-composition` shares its
tables with `composition-seed` (`StrongsCompositionChecks`, `StrongsCompositionLinks`), so the setup status shows it green once those hold rows (e.g. from the seed); run it by key (rerunnable) to refresh; in a fresh "all" run
both are red and both run in order. (4) Coverage per source/language is the 0034.6 measurement (unchanged by the runner: Greek 4,129 of 11,035 keys, Hebrew/Aramaic 5,596 of 11,682, strongs-dict 9,551, abbott-smith-hyphen 117, abbott-smith-paren 57).
(5) `SetupStatusServiceDatabaseTests` step count set to 27 (the catalog count; the 25 there was stale). Not run: that test and the other DNS-bound DB tests.

### 0034.6 done (2026-12-06): pure `StrongsCompositionBuilder` (0.19.4)

`UnshackledWord.Seeding/Derived/StrongsCompositionBuilder` (pure; `Build(lexicon rows, dictionary entries)` returns `Links`, `Checks`, `Pairs`, `Report`; origins
`strongs-dict`, `abbott-smith-paren`, `abbott-smith-hyphen`). Tests: `StrongsCompositionBuilderTests` (43: per phrase, per mapping step, Abbott-Smith, report) and the golden
file `tests/UnshackledWord.Tooling.SeedDb.Tests/Seeding/Golden/composition-golden-pairs.csv` (41 rows, keys only, embedded resource). The real-data golden test runs when
`UNSHACKLEDWORD_COMPOSITION_GOLDEN_DIR` points to a folder with `lexicon.json` (JSON export of `StepStrongsLexicon`), `greek.js`, `hebrew.js`; it passed on the dev DB export (all 41).
**Measured** on the dev DB lexicon (22,717 entries) and the pinned dictionaries (14,197 entries): 9,277 links on 9,725 keys with a result (42.8 %): Greek 4,129 of 11,035 keys
(many keys are extended entries G9xxx without a dictionary entry), Hebrew/Aramaic 5,596 of 11,682. Keys per origin: strongs-dict 9,551, abbott-smith-hyphen 117, abbott-smith-paren 57.
Links per kind: derivedFrom 4,964, prefix 1,307, stem 1,291, compoundPart 971, variantOf 633, borrowedFrom 111. Checks: links 7,482, primitive 1,800, foreign 443. Greek-Hebrew pairs: 110.
Skipped: ambiguous 1,816 (1,730 are a component number with several STEP rows, 620 numbers, 3 parent side; typical `G3624G`/`G3624H` both οἶκος), unparsed 1,424 (akin to, corresponding to,
cross-language numbers, uncertain), partial 507 (a part without a number: `and (to rub)`), open 236 (`from the same as` target without components), unmapped 146 (number without row).
Source 1 and source 2 disagree on 305 keys (source 1 wins; list in `Report.Disagreements`).
Deviations / decisions to confirm: (1) the five-step rule leaves many components ambiguous because STEP splits a number into rows that all have an `Extra` letter and the same spelling;
a tie-break (e.g. the first row of the number) would raise coverage a lot but is a guess, so it is not built. (2) `the same as`, `a form of`, `for`, `contracted from`, `a variation of` etc.
are written as `variantOf` (633 links); `corresponding to` (Aramaic, 409) and `akin to` are not written. (3) `G1` (Α) becomes the form `ἀ-` (prefix, no key) because G0001G/G0001H are the
letter alpha. (4) Hedged primitive/foreign phrases (`apparently a primary word`) still write the check (checks carry no Hedged flag). (5) Abbott-Smith (a) takes the Greek words of the
parenthesis up to the first non-Greek piece (a gloss ends it); all must resolve to one key, else the entry is skipped; (b) `ἀν-` is skipped as ambiguous (privative or ἀνά). Source 2 only
fills Greek keys without a source-1 result. (6) `VocabRootPrefill.ResolveRoot` is now public and `TryPrepositionKey` is new (reuse, no behaviour change). (7) The prefix table in code is
ἀ- (form), εὐ- (G2095), δυσ-, ἀρχι-, ἡμι-, νη-, ἀμφί- (forms); not yet shared with the AI validator (0034.8). The tests ran on the host runner; DB-dependent tests fail with the pre-existing DNS error.

### 0034.5 done (2026-12-06): Strong's dictionary import (0.19.3)

`UnshackledWord.Seeding/OpenScriptures`: `StrongsDictionaryDownloader` (cache `temp/SeedData/OpenScriptures/<commit>/`, `commit.txt` written after both
files), pure `StrongsDictionaryParser` (also `NormalizeKey`), `StrongsDictionaryImporter` (skips when the table holds exactly the pinned commit);
`IStrongsDictionaryRepository` (replace in one transaction). Pinned commit `0acd2f251c2d35ff8db2dece4e0593979d3ac223` in the SeedDb and WebApi
`appsettings.json` (`StrongsDictionary:Commit`). Catalog step `strongs-dictionary` (other, download, requires `books`, not resumable) before
`composition-seed`; setup page entry, About attribution (CC-BY-SA, link, "not redistributed"). Real files parsed with the parser: Greek 5,523 entries
(5,510 derivations), Hebrew 8,674 entries (8,669 non-empty derivations of 8,670 keys; one is empty), 0 rejected, no letter-suffixed keys in the files,
20 entries without `strongs_def`. Deviations: the import against the dev DB was **not run** (the host cannot resolve the DB; no credentials looked up), so
the dev DB still has no dictionary rows; run SeedDb or the setup step once. `strongs-links` does not yet require `strongs-dictionary` (comes with the
`strongs-dict` pairs). The dictionary files contain unpadded keys (`G489`, `H1`) and `module.exports` lines.

### 0034.1 measured (2026-12-06): keys

Copy `uw_0034_test` of the dev DB (Postgres 18.6), dropped afterwards. Generated `StrongsKey` + unique index on
`StepStrongsLexicon` (22,717 rows), both key tables as in [03-data-model.md](03-data-model.md), 15,060 synthetic
link rows (13,255 confirmed, 681 form-only) on 8,794 parents (1 component: 3,999, 2: 3,504, 3: 1,111, 4: 180;
popular components skewed), 18,233 check rows, ~20 % of the lexicon unchecked. `EXPLAIN (ANALYZE, BUFFERS)`,
11 runs each, median of the last 9 (warm cache):

| Query | Keys | Id fallback (`…LexiconId` + FKs) |
|---|---|---|
| Summary G1598 (3 components) | 0.082 ms (+0.23 ms planning), 26 buffers | 0.059 ms |
| Summary H1870G…L (6 variant keys, 5 components) | 0.091 ms (+0.23 ms planning), 40 buffers | 0.073 ms |
| Coverage (per language, outcome, status, source; 95 groups) | 24.1 ms, 1,312 buffers | 20.7 ms |

- Summary plan (keys): `Index Scan StrongsCompositionLinks_PK` (`ParentKey = ANY(keys) AND Status = 'confirmed'`)
  → Sort/Unique (dedup by component) → Nested Loop `Index Scan StepStrongsLexicon_StrongsKey_UQ` → Nested Loop
  `Index Scan StatsStrongs_UQ` (`Lang = left(key, 1)`, `StrongsKey`); state via `Index Scan
  StrongsCompositionChecks_PK`. No seq scan. Not index-only in the strict sense (lemma/gloss/counts come from the
  heap), which no variant can avoid; the acceptance means index scans only.
- Coverage plan: Hash Left Join of two seq scans (lexicon, checks) → HashAggregate. A full count has to read both
  tables; 8x under the limit.
- Decision: **keys**. The id fallback is faster by ~0.02 ms and ~3 ms, irrelevant against its re-resolve cost.
- **Design fix found:** `lpad("Number"::text, 4, '0')` truncates: STEP Greek goes up to G21502 (1,485 rows ≥ 10000),
  so the sketch gives 21,233 distinct keys for 22,717 rows and the unique index fails (`G2143` duplicated). With
  `lpad(…, GREATEST(4, length(…)), '0')` (same as C# `{Number:D4}`, which `StatsStrongs`/`VocabStrongs` use, e.g.
  `G20194`) all 22,717 keys are unique; 17,008 of 17,035 `StatsStrongs` keys match. The key regex is
  `[0-9]{4,5}`; `Extra` is case-sensitive (`H2148v` and `H2148V` both exist), the deterministic default collation
  keeps them apart. Aramaic (669 rows) uses `H` and collides with no Hebrew key. All functions are immutable, the
  `ADD COLUMN IF NOT EXISTS` runs twice. [03-data-model.md](03-data-model.md) is corrected.
- **Inserts still work:** the only writer of `StepStrongsLexicon` is `StepStrongsRepository.BulkInsertAsync`
  (`INSERT … (explicit column list) SELECT * FROM UNNEST(…) ON CONFLICT DO NOTHING`), called by
  `StepDataStrongsImporter` and `InsertMissingAsync` (`step-lexicon-repair`); the column list has no `StrongsKey`
  (tested: insert fills `G29999a`). `DboExtensions.ToDbo` only builds the DBOs; no `COPY`/binary importer touches the
  lexicon. Test inserts: `VocabLexiconGeneratorDatabaseTests` has a column list (fine);
  `SourceWordSearchDatabaseTests` creates its own table. `ON CONFLICT DO NOTHING` now also skips duplicate keys
  (none in the STEP data).

### 0034.2 done (2026-12-06): schema and repository, 0.19.0

- Migration `0063_StrongsComposition.sql`: generated `StepStrongsLexicon."StrongsKey"` + `StepStrongsLexicon_StrongsKey_UQ`
  (DDL as measured in 0034.1), `StrongsCompositionLinks`, `StrongsCompositionChecks`, `StrongsDictionary`,
  `StrongsCompositionRunItems`, mode `composition` in `AgentRuns_Mode_CK`, source `strongs-dict` in
  `StrongsGreekHebrewLinks_Source_CK`. Keys without FKs to the lexicon; CHECKs on kind, status, source, outcome,
  position, component (key or form), self link and the key pattern on every key column.
  `MigrationsHealthCheck.ExpectedMigration` = 63 (was still 61; 0062 had not bumped it).
- **Deviation from the sketch:** `StrongsCompositionChecks` PK is (`Key`, `Status`) instead of (`Key`), so a confirmed
  and a proposed verdict can coexist ([03-data-model.md](03-data-model.md), [02-decisions.md](02-decisions.md)).
  Also added beyond the sketch: `Position >= 1`, FKs of links/checks to `AgentRuns` (SET NULL) and `Users`.
- Code: `AgentModes.Composition` (constant only, no executor yet); `Domain/Models/Dbo/Composition`
  (`StrongsCompositionLinkDbo`, `StrongsCompositionCheckDbo`, `StrongsComposition` values, `IsValidKey`, `State`);
  `Application/Features/Composition/IStrongsCompositionRepository` (`GetConfirmedAsync(keys)`: confirmed parts with
  the component's lexicon entry, merged over variant keys, plus state; `GetEntryAsync(key)`: both sets and checks);
  `Infrastructure/Composition/StrongsCompositionRepository` (Dapper, `StrongsCompositionSql`), registered scoped.
- Tests: `StrongsCompositionTests` (Application, 18 cases: key rule, state precedence, variant merge, proposal does not
  count); `StrongsCompositionDatabaseTests` (Infrastructure, skipped without `UNSHACKLEDWORD_TEST_POSTGRES`): unique and
  5-digit key, the CHECKs (bad kind, missing component, self link, malformed parent/component/check key, bad outcome),
  confirmed + proposed check on one key, confirmed read with lexicon join. The test host does not resolve here, so
  the same cases were run by hand on the dev DB (`postgres-test-db`) in a rolled-back transaction: all rejected by
  the named constraint, the reads return the parts in position order with lemma/gloss, the summary query uses
  `StrongsCompositionLinks_PK` (index scan).
- Migration applied twice by `psql` on the dev DB without error (second run: only "already exists, skipping"
  notices); the DbUp journal there does not list 0062/0063 yet, both scripts are idempotent. 22,717 lexicon rows,
  22,717 distinct keys.
- STEP re-import: `StepStrongsRepository.BulkInsertAsync`'s statement shape (column list without `StrongsKey`, `UNNEST`,
  `ON CONFLICT DO NOTHING`) inserts and fills `G29999a`; deleting a lexicon row leaves its composition rows untouched
  (no FK). `StepStrongsLexiconDbo` deliberately has no `StrongsKey` property (reads use SQL).

### 0034.3 / 0034.3f done (2026-12-06): summary contract and state lines, 0.19.1

- Backend: `GetStrongsSummaryResponse` gained `compositionState` (default `unchecked`) and `composedOf` (always a list)
  with `ComposedOfItemResponse`; `StrongsSummaryService` takes `IStrongsCompositionRepository` and fills both on the live
  and the snapshot path (`GetConfirmedAsync` over the match keys). Component counts come per component key from the
  snapshot (`GetSnapshotStrongsAsync`, verses from the merged book counts) or, without a snapshot, the live book counts;
  forms get 0. `hedged` is only sent when true. Tests in `StrongsSummaryServiceTests` (unchecked, live, snapshot with
  position order and counts). New Bruno file `Elberfelder/GetStrongsSummary.bru`; backend spec draft updated.
- Frontend: `comingSoon` stub and `composedOf.soon` removed; `EmptyState` per state (`unchecked`, `primitive`,
  `foreign`, `unknown`, de + en); `links` renders nothing until 0034.7f. Types `CompositionState`, `ComposedOfItem`;
  fixtures and `StrongsStatsHeader.test.tsx` updated per state. No component changed, `Components.md` untouched.
- Not verified: the live call `.../strongsSummary/strongs/G1577` (the API needs the DB password, which is not in the
  environment; Postgres requires SCRAM auth). Covered by the service tests only.

### 0034.4 / 0034.4f done (2026-12-06): seed and setup step, 0.19.2

- `Infrastructure/Seed/Composition`: `CompositionSeedLines` (CsvHelper maps, `Key,Outcome,Source` and `Key,Position,Kind,ComponentKey,ComponentForm,Hedged,Source`), `CompositionSeed` (export queries sorted ordinal by key then position, `BuildSets` validation, pure `Decide`, import), `CompositionSeedService` (export with the `composition` manifest part, import, `dryRun` = same import rolled back). `SeedLayout.Composition*Path`, `SeedManifest.Composition`, DI registered.
- Import works per Strong's key (check row plus its links = one set): no local set = insert; equal = unchanged; a local set with a `human` row is kept against a seed set without one (`keptHuman`); otherwise the seed set replaces the confirmed rows of that key as a whole (a seed `human` set replaces a non-human one). Proposed rows are never touched. Counts: `inserted`, `updated`, `unchanged`, `keptHuman`, `skipped`, `unknownKeys`.
- Deviation: an unknown key (not in `StepStrongsLexicon`) is imported anyway and counted as `unknownKeys`, as 04-seed.md says, not as `skipped`. `skipped` counts keys with an invalid or duplicate line (whole key dropped, listed in `skippedRows`).
- Superseded (0.19.16): the seed import now follows the source priority too; see the status line.
- SeedDb verb `composition-seed export|import [--dry-run] [--dir DIR]`; catalog step `composition-seed` (group other, requires `books`, placed after `lxx-tags`, note `nothingToImport`, resumable), runner `Seeding/Composition/CompositionSeedRunner` (idempotent, always imports). The catalog now has 25 steps. `strongs-dictionary` and `strongs-composition` do not exist yet (0034.5/0034.7), so they are not required.
- Committed `assets/seed/composition/checks.csv` and `links.csv` (header only) and the `composition` entry in `assets/seed/manifest.json` (rows 0).
- Setup page: `composition-seed` in `types.ts`, `testServer.ts`, `catalog.ts` (link to `/edit/imports`), i18n de ("Wortbildung (Seed)") and en ("Word composition (seed)"); counts in `testServer.test.ts`, `SetupPage.test.tsx`, `SeedCatalogTests`, `SeedRunPlannerTests`, `SetupStatusServiceDatabaseTests` raised by one.
- Tests: `CompositionSeedFileTests` (unit: format, CRLF, empty files, validation, `Decide`) pass; `CompositionSeedDatabaseTests` (export, round trip identical and second import 0 changes, `human` kept, proposals untouched, unknown key counted, empty files) are written but could not run here (test DB host does not resolve, same as the existing `*DatabaseTests`); not yet verified against Postgres.
