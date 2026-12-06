# 0034 · Seed and setup steps

## Files (CC0, `assets/seed/composition/`)

The tables and the seed use the same key (`G1537`, `H1254A`; also the form of `VocabStrongs."StrongsKey"`), so
export and import are plain copies with no id resolution. No STEP or Strong's text, no glosses, no lemmas. Rows
sorted by key, then position. Each file gets row count and sha256 in `assets/seed/manifest.json`.

`checks.csv`

```
Key,Outcome,Source
G1074,links,text-parse
G1519,primitive,text-parse
H0001,unknown,ai
```

`links.csv`

```
Key,Position,Kind,ComponentKey,ComponentForm,Hedged,Source
G1521,1,prefix,G1519,,0,text-parse
G1521,2,stem,G0071,,0,text-parse
G0094,1,prefix,,ἀ-,0,ai
G0094,2,stem,G1342,,0,ai
```

- Only **confirmed** rows are exported. `UserId`, `AgentRunId`, `Note` and dates are not (local facts; user ids
  are personal data; a note could quote lexicon text).
- Text-parse rows are exported too: a fresh install gets them from the seed even before its own builder runs,
  and a diff of the seed shows what a builder change did.
- Import: a key missing in this installation's lexicon is imported anyway (keys do not depend on the lexicon) and
  counted as "n Schlüssel nicht im Lexikon". A differing seed set follows the source
  priority `human` > confirmed `ai` > `vocab` > `text-parse` (rank of a set = its highest row): it replaces the local confirmed set only when its rank is equal or
  higher; otherwise the local set is kept and counted in `keptHuman` (local `human`) or `keptHigher` (local `ai`/`vocab`/`text-parse`). Equal sets are skipped. A second import changes 0 rows.

## Code (copy the LXX seed shape)

- `Infrastructure/Seed/Composition`: `CompositionSeedLines` (CsvHelper), `CompositionSeed` (export query, import
  upsert, dry-run for the preview), `CompositionSeedService`; SeedDb verb `composition-seed` (`export` | `import`,
  `--dry-run`), like `LxxSeedVerb`; maintainer job endpoints ([08-api.md](08-api.md)).

## Setup catalog (`Seeding/Catalog/SeedCatalog.cs`)

| Key | Group | Source | Runner | Requires | Tables | Note |
|---|---|---|---|---|---|---|
| `strongs-dictionary` | other | download (GitHub) | `StrongsDictionaryImporter` | `books` | `StrongsDictionary` | pinned commit, cached in `temp/SeedData/OpenScriptures/` |
| `composition-seed` | other | assets | `CompositionSeedRunner` | `books` | `StrongsCompositionChecks`, `StrongsCompositionLinks` | `NothingToImport` when empty |
| `strongs-composition` | derived | assets | `StrongsCompositionRunner` | `step-lexicon`, `strongs-dictionary`, `composition-seed` | `StrongsCompositionLinks` | rerunnable |

`strongs-links` additionally requires `strongs-dictionary` for the `strongs-dict` pairs. Each new step needs the
setup page entries (`lib/setup/types.ts`, `lib/setup/testServer.ts`, i18n de/en) and updates of
`SeedCatalogTests`/`SeedRunPlannerTests`, as `strongs-links` had. The SeedDb CLI runs all three by default.

The composition seed runs at setup (unlike the vocab seed): it holds no learner state and the Strong's page needs it
on a fresh install. Later updates come through "Importe" (`/edit/imports`).

## STEP re-import

With keys there is nothing to protect: a re-import neither deletes nor renumbers composition rows, so the
export-before-delete safety net of the first draft is dropped. A key that disappears from STEP shows up in data
quality. Only under the [id fallback](03-data-model.md#keys-and-the-fallback) would a re-resolve hook after the
`step-lexicon` step be needed; it is then part of 0034.2.
