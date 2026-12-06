# 0036 · Design

## Maintainer decisions (2026-12-06)

- The Strong's page (`/bible/strongs/:strongsNumber`, `StrongsStatsHeader` area) shows the English Open Scriptures dictionary entry
  (`StrongsDictionary`) and the English STEP lexicon description (`StepStrongsLexicon.Lexicon`), although English.
- A maintainer-only button translates each text to German with AI. German texts live in their own table, keyed by Strong's key
  like the composition tables (migration 0063): no FK, a STEP or dictionary re-import leaves them alone.
- Display rule per text: approved German = German only; German not approved = English and German (marked as unapproved AI text);
  no German = English only. Unapproved German is shown to maintainers only.
- German texts go into the repo seed with a `Status` column like the composition seed (roadmap 0035 rule): proposals are exported,
  an approved text wins on import, a proposal never replaces an approved text.

## Table `StrongsGermanTexts` (migration 0064)

| Column | Type | Notes |
|---|---|---|
| `Key` | varchar(10) | `lexicon`: `StepStrongsLexicon.StrongsKey` (H1254A); dictionary kinds: `StrongsDictionary.Key`, base number without letter (H1254) |
| `Kind` | varchar(12) | `lexicon` \| `derivation` \| `strongsDef` \| `kjvDef` |
| `Status` | varchar(10) | `proposed` \| `approved` |
| `Text` | text | plain German, no markup, 1..20000 chars |
| `Source` | varchar(10) | `ai` \| `human` (an approved AI text keeps `ai`; a maintainer edit is `human`) |
| `SourceHash` | varchar(64) | SHA-256 hex of the raw English value translated; differs from the current value = outdated |
| `Model`, `AgentRunId`, `UserId`, `UpdatedAt` | | provenance; `AgentRunId` ON DELETE SET NULL; never in the seed |

- PK `(Key, Kind, Status)`: at most one approved and one proposed text per key and kind, side by side, as `StrongsCompositionChecks`.
  Chosen over one row per `(Key, Kind)` with two text columns because a re-translation must wait as a proposal beside the approved
  text, approve is a move (delete approved, update proposed) and the seed and review code stay the same shape as composition.
- One row per dictionary part instead of three columns: every part has its own status and hash, and an empty part needs no row.
- CHECKs: key pattern (dictionary kinds without letter), kind, status, source, non-empty text, hash format. Partial indexes on open
  proposals (`Kind`, `Key`) and on `AgentRunId`.
- Code: `Domain/Models/Dbo/StrongsGerman`, `Application/Features/StrongsGerman` (`IStrongsGermanTextRepository`, pure `StrongsGermanTextView`),
  `Infrastructure/StrongsGerman/StrongsGermanTextRepository` (read by keys, upsert proposal, approve, human save, delete proposal).

## API: Strong's summary (`GET api/elberfelder/strongsSummary/strongs/{strongs}`)

Two optional fields; the server returns data and status, the frontend applies the display rule.

```json
"lexiconText": { "key": "H1254A", "english": "1) to create\n1a) (Qal) …", "englishTruncated": true,
                 "german": "…", "germanStatus": "approved", "germanSource": "ai", "germanOutdated": true, "proposalPending": true },
"dictionary":  { "key": "H1254", "derivation": { "english": "a primitive root;" },
                 "strongsDef": { "english": "…", "german": "…", "germanStatus": "proposed", "germanSource": "ai" }, "kjvDef": { … } }
```

- English lexicon text: markup stripped, `<br>` kept as `\n` (`LexiconTextCleaner.CleanLines`), shortened to 3000 characters
  (as the composition review dialog). Rendered as plain text with `white-space: pre-line`; no HTML from the server.
- `lexiconText` only when one lexicon entry matches (the request key, else the only entry); a number with several variants has none.
- `german` is the approved text; for maintainers the proposal when nothing is approved (`germanStatus` tells which).
  `proposalPending` (maintainers): approved shown, a newer proposal waits.
- Dictionary texts without imported dictionary row: approved German is still shown without English.
- Maintainer responses are `Cache-Control: no-store`; public stays `public, max-age=60`.

## Seed `assets/seed/strongs-german/texts.csv`

Columns `Key,Kind,Status,Source,SourceHash,Text`, sorted by key (ordinal), kind, status. Never English, user, run, model or date.
Manifest part `strongsGerman`. Import per key and kind (`StrongsGermanSeed.Plan`): approved seed text inserts, is unchanged, or replaces
a differing local approved text of equal or lower source rank (human > ai), else `keptHuman`; a written approved text discards the local
proposal; a proposed seed text is inserted only when there is neither an approved text nor a proposal. Counters as the composition seed
plus `unknownKeys` (English source missing here). Plumbing: SeedDb verb `strongs-german-seed export|import [--dry-run] [--dir DIR]`,
setup step `strongs-german-seed` (group other, note "nothing to import"), jobs `POST api/maintainer/strongs-german/seed/export|import`,
`GET …/import/preview` (operations `strongsGermanSeedExport` / `strongsGermanSeedImport`).

## Phases

| # | Phase | Depends on | Done when |
|---|---|---|---|
| 0036.1 | Table, repository, summary fields, seed plumbing, tests (0.20.0) | – | migration runs twice in the dev DB; summary returns `lexiconText`/`dictionary`; seed round trip test |
| 0036.2 | AI translate job + maintainer endpoints (translate one entry, approve, edit, reject; new `AgentRuns` mode) | 0036.1 | a maintainer call writes a proposal with `SourceHash`, `Model`, `AgentRunId`; approve/edit/reject change the rows |
| 0036.3 | UI: texts in `StrongsStatsHeader`, translate/approve/edit buttons for maintainers, Importe card | 0036.2 | display rule visible on the Strong's page; Importe card previews and imports the seed |

## Open questions

- Licence: German translations of STEP lexicon text (CC BY) and of the Open Scriptures dictionary are derived text. The repo is CC0 and
  STEP data is never redistributed; exporting `lexicon` rows to the seed needs a maintainer decision before the first export.
- Should `kjvDef` be translated at all (it lists KJV renderings, German makes it a gloss list)? The table allows it.
- Phase 2 decides what English the AI gets for long lexicon texts (full raw text vs. the 3000-character display cut).
