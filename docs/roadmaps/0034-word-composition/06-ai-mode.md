# 0034 · Agent mode `composition`

Copies the shape of `vocab-root` (roadmap 0030.4): `VocabRootRunService` / `VocabRootRunExecutor` /
`VocabRootAnswerValidator` / `VocabRootPackage`, prompts in `assets/agent-prompts/`, run report table,
personal AI keys (roadmap 0032) for who pays.

## Run record

| `AgentRuns` column | Meaning in mode `composition` |
|---|---|
| `Mode` | `composition` (new `AgentModes.Composition`) |
| `BibleBookId` | lexicon `LanguageId` (0 Hebrew, 1 Aramaic, 2 Greek); no FK on the column |
| `FromHebRefId` / `ToHebRefId` | priority rank range of the selection (1-based, see [07-vocab.md](07-vocab.md#priority)) |
| `IncludeConfirmed` | option "Geprüfte erneut prüfen": also send entries that have a check row (not `human`) |
| `BatchSize` | entries per model call (default 25, 1..200) |
| `MaxTokens` / `MaxCostUsd` | limits; the executor stops before a batch that would cross them (status note says so) |

## Selection

Entries of the chosen language with **no check row** (unchecked), ordered by priority rank, cut to the rank range
and to `Limit` (max 2,000 per run). Proper names (STEP morphology `N:N-…P`/`H:N-…P` style codes, the same rule the
vocab uses for `IsProperName`) are left out; their etymology is out of scope.

## Package per entry (`CompositionPackage`, pure)

- key, lexicon word, transliteration, English gloss, morphology code;
- the lexicon text, cut to the first 600 characters, HTML tags stripped (sent to the model at run time, never stored);
- the **Strong's dictionary entry** from `StrongsDictionary` ([05-text-parse.md](05-text-parse.md#source-1-strongs-dictionaries-open-scriptures)):
  `derivation` (with its Strong's numbers already mapped to STEP keys or marked ambiguous) and `strongs_def`,
  e.g. "from an unused root meaning to scorch" for the model to turn into root letters;
- the text-parse result for this entry, if any (ambiguous candidates, unparsed phrase);
- **candidate entries**: up to 12 lexicon entries (key, word, gloss) from: the STEP rows of every Strong's number in
  the derivation, ambiguous parse candidates, entries whose
  spelling is a substring or prefix-stripped form of the word, the preposition and prefix tables, and the vocab
  root and root siblings ([07-vocab.md](07-vocab.md#3-prompt-context)).

The static prompt prefix (rules, kinds, prefix table, examples) is cached; prompts `composition-greek-v2.md`
and `composition-hebrew-v2.md` (Hebrew also serves Aramaic, with a note). v2 (0.19.19) follows the first real run with
gemma4:31b (~270 rejected items: stems/compound parts without a key, `unknown` as a key, invented prefix forms, `foreign`
with parts, non-Hebrew root letters, ~800 skipped entries). It adds, without loosening the validator: every entry gets
an answer (`unknown` when unsure), a part needs a given key, no key for a part means `unknown` for the entry, wrong/right
examples. v1 files stay for history (runs record the prompt version); the newest file is used.

## Answer (JSON per entry)

```json
{ "key": "G0094", "outcome": "links", "confidence": "high",
  "parts": [ { "kind": "prefix", "form": "ἀ-" }, { "kind": "stem", "key": "G1342" } ],
  "note": "privative ἀ- + δίκαιος" }
```

`outcome` is `links`, `primitive`, `foreign` or `unknown`; `parts` only with `links`; a part may carry
`"hedged": true`.

## Validator (`CompositionAnswerValidator`, pure, shared with the editor)

- every `key` exists in the lexicon (`StepStrongsLexicon."StrongsKey"`) in an allowed language: same language;
  Aramaic → Hebrew for `root`; Greek ↔ Hebrew only for `borrowedFrom`;
- every `form` is in the closed prefix table or, for `root`, is two to four Hebrew consonants;
- kinds fit the language (`prefix`/`stem`/`compoundPart` Greek; `root` Hebrew/Aramaic; `derivedFrom`,
  `variantOf`, `borrowedFrom` both);
- `stem` at most once and last; prefixes before it; positions contiguous from 1;
- no part is the entry itself; no cycle with a confirmed set;
- answer key matches a package key; one answer per entry.

A broken answer → run item `rejected` with the reason. `confidence: low` → run item `flagged`, nothing written.
Valid answers → proposed links + proposed check row (`Source = 'ai'`, `AgentRunId`). An entry with a `human` row is
never sent; with any other confirmed row only under `IncludeConfirmed`, and then the answer is only a proposal.
Text-parse rows are never sent for review; the AI only sees entries without a check row (or with
`IncludeConfirmed`, where a disagreement with a text-parse set is listed as a run item `flagged`).

## Review and confirm

Proposals are listed per entry on Wartung, tab "Wortbildung" ([09-ui.md](09-ui.md#review)). Confirm moves the
proposed set to confirmed (replacing the old confirmed set), reject deletes the proposal and its check row, edit
saves a `human` set. Bulk confirm of all `high` proposals of a run is allowed after a spot check.

## Starting a run

- Wartung: `api/maintainer/composition/runs` (estimate, start, `{runId}/report`), run card reusing
  `pages/VocabAgentRunCard` (`kind="composition"`).
- AgentWorker CLI: `estimate|run --mode composition --lang greek|hebrew|aramaic [--from-rank N --to-rank M]
  [--limit N] [--batch-size N] [--include-checked] --profile … [--model …] [--max-tokens N] [--max-cost USD]`.
  `resume` must dispatch by mode (today it always calls `AgentRunExecutor`); fix it for the vocab modes too.
- `AgentRunManager` dispatches `composition` to `CompositionRunExecutor`.
