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

Licence (decision 2026-12-06): the export keeps writing proposed (unreviewed AI) rows beside approved ones, because AI tokens cost money and a bulk
run may not be approved at once; an approved text still always wins. `assets/seed/strongs-german/LICENSE.md` (static, committed, not touched by the
export) says the texts are German translations of STEP lexicon texts (CC BY 4.0, Tyndale House) and of the Open Scriptures Strong's dictionary
(public-domain Strong's text, CC-BY-SA digital files), so they carry those licences and not CC0, and that `proposed` rows are unreviewed machine
translations. Frontend phase: add the same attribution to the About text next to the existing STEP/Open Scriptures lines (`de.ts` / `en.ts`).

## Phases

| # | Phase | Depends on | Done when |
|---|---|---|---|
| 0036.1 | Table, repository, summary fields, seed plumbing, tests (0.20.0) | – | migration runs twice in the dev DB; summary returns `lexiconText`/`dictionary`; seed round trip test |
| 0036.2 (done, 0.20.1) | AI translate job + maintainer endpoints (translate one entry, approve, edit, reject; new `AgentRuns` mode) | 0036.1 | a maintainer call writes a proposal with `SourceHash`, `Model`, `AgentRunId`; approve/edit/reject change the rows |
| 0036.3 (done, 0.20.2) | UI: texts in `StrongsStatsHeader`, translate/approve/edit buttons for maintainers, Importe card | 0036.2 | display rule visible on the Strong's page; Importe card previews and imports the seed |

## Open questions

- Licence: decided, see the seed section (LICENSE.md in the seed folder).
- Decided in 0036.2: `kjvDef` is not translated (the table still allows it); the AI gets the full cleaned lexicon text up to 12000 characters (a longer text is skipped, not cut; the display cut stays 3000).

## Phase 2 (0036.2): AI translation

- Mode `strongs-german` (migration 0065, AgentRuns `BibleBookId` 0, `FromRefId` 1, `ToRefId` = entry cap, `IncludeConfirmed` = includeRejected); prompt `strongs-german-v1.md`; answer `{"texts":[{"kind","german"}]}`. One call per entry (lexicon text plus derivation and strongsDef of its base key); rejected texts are asked once more with the problem.
- `StrongsGermanValidator` (pure): not empty, 20000 chars max, no markup the English lacks, same non-empty line count, length ratio 0.4 to 3 (English under 20 chars: German at most 120), same Strong's numbers, `chapter:verse` references and Greek/Hebrew words (multisets, NFC), not an unchanged copy. A rejected answer is never stored; it is listed in `StrongsGermanRunItems` (bulk) or in the response (on demand).
- Bulk selection: STEP lexicon rows with English text and no German row (any status) for lexicon, derivation or strongsDef; occurrences of `StatsStrongs` descending; entries with a run item are left out unless `includeRejected`. Dictionary parts go to the first entry of a base key. Caps: entry cap 1..500 (default 100), profile/model `MaxTokensPerRun`/`MaxCostPerRun` or the request's; the run stops before the entry whose estimate passes a cap. Resume selects again (up to the cap more entries).
- Endpoints (maintainer, `api/maintainer/strongs-german/`): `POST translate`, `POST runs/estimate`, `POST runs`, `GET runs/{runId}/report`, `POST approve|edit|reject` (`{key, kind[, text]}` returning `{key, kind, approved, proposed}`).
