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
