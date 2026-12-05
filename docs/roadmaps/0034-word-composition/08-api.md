# 0034 · API

FastEndpoints, Dapper, FluentValidation, contracts in `Domain.WebApi`. Public routes `AllowAnonymous()` and
rate-limited like other reads; every `api/maintainer/*` route needs Admin/Maintainer.

## Public: summary (`Endpoints/Elberfelder/GetStrongsSummary`)

`GetStrongsSummaryResponse` gains:

```ts
compositionState: "unchecked" | "links" | "primitive" | "foreign" | "unknown";  // confirmed check only; proposed counts as unchecked
composedOf: ComposedOfItem[];        // confirmed links, by position; [] when none (never omitted)
interface ComposedOfItem {
  position: number;
  kind: "prefix" | "stem" | "compoundPart" | "derivedFrom" | "root" | "borrowedFrom" | "variantOf";
  hedged?: boolean;                  // "wahrscheinlich"
  strongs?: string;                  // "G1909"; absent when only a form is known
  form?: string;                     // "ἀ-", Hebrew root letters
  lemma?: string; transliteration?: string; gloss?: string;
  occurrenceCount: number; verseCount: number;   // from the stats snapshot, live fallback as the summary does; 0 for forms
  source: "text-parse" | "vocab" | "ai" | "human";
}
```

Read by a new `IStrongsCompositionRepository.GetConfirmedAsync(keys)` (Infrastructure), called by
`StrongsSummaryService` with the match keys (union over variants, deduplicated by component); components join
`StepStrongsLexicon` on the generated `StrongsKey` (plan checked in 0034.1). A component key missing in the
lexicon is returned with `strongs` only. In 0034.3 the repository exists but the tables are empty, so the endpoint returns `composedOf: []` and
`compositionState: "unchecked"`. `docs/drafts/strongs-stats-backend-spec.md` and the Bruno file are updated.

## Maintainer

| Route | Purpose |
|---|---|
| `GET api/maintainer/composition/status` | coverage per language: unchecked / links / primitive / foreign / unknown, confirmed vs proposed, per source |
| `GET api/maintainer/composition/entries/{strongs}` | confirmed and proposed sets, check rows, run id, for the editor |
| `PUT api/maintainer/composition/entries/{strongs}` | save a `human` set: `outcome` + `parts[]` (same shape as the AI answer), validated by `CompositionAnswerValidator`; confirmed at once |
| `GET api/maintainer/composition/proposals?lang=&runId=&confidence=&page=` | entries with proposals, paged, with the confirmed set beside them |
| `POST api/maintainer/composition/proposals/confirm` | body `keys[]` (or `runId` + `confidence: "high"` for bulk) |
| `POST api/maintainer/composition/proposals/reject` | body `keys[]` |
| `POST api/maintainer/composition/runs/estimate`, `.../runs` (start), `GET .../runs/{runId}/report` | agent mode ([06-ai-mode.md](06-ai-mode.md)) |
| `POST api/maintainer/composition/parse` (`dryRun`) | rerun the text pre-fill as a `SeedJobRunner` job; result = counts and the diff to the previous run |
| `POST api/maintainer/composition/from-vocab` | run `VocabCompositionSync` as a job |
| `POST api/maintainer/composition/to-vocab` (`dryRun`) | write-back preview / apply ([07-vocab.md](07-vocab.md#4-write-back-to-vocab-roots)); result = per-key list with action |
| `POST api/maintainer/composition/seed/export`, `GET .../seed/import/preview`, `POST .../seed/import` | seed jobs ([04-seed.md](04-seed.md)) |

Every write sets `UserId` and `UpdatedAt`, and writes link and check rows in one transaction. Confirm and reject
return the new state of the entry so the list can update one row.

## Data quality

New group "Wortbildung" in data quality: check row without matching links (drift), component in another
language than allowed, confirmed cycle (A → B → A), parent or component key not in the lexicon (after a STEP re-import), open
write-back conflicts with vocab roots.
