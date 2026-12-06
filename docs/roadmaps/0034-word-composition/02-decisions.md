# 0034 · Decisions

## Maintainer requirements (written, 2026-12-05)

- **Order:** foundations (table, seed design, empty `composedOf`, UI state line) → text pre-fill → AI run with the
  existing agent worker → vocab list as help → full frontend (list, review, edit, coverage, seed jobs).
- **Link row:** parent, component, Kind, Position, Status (`proposed`/`confirmed` as in `LxxHebrewLinks`), Source,
  UserId, UpdatedAt. "Checked, nothing known" must be distinguishable from "unchecked".
- **Pure builder plus runner** as a derived setup step, like `strongs-links`. **AI:** new mode `composition` of the
  existing agent run infrastructure, answers validated against existing lexicon entries, maintainer review, cost limits.
- **Licence:** CC0 app and data. STEP and Open Scriptures data are downloaded on the fly and never redistributed;
  the seed carries keys, kinds and positions only.
- **Access:** public read; every write needs login; maintainer writes are Admin/Maintainer.
- **Version:** the first code row bumps to 0.19.0, every later row the build number; one local commit per row.

## Maintainer decisions on the open questions (2026-12-06)

1. **Unchecked entries show a state line**; the section is never hidden.
2. **Aramaic entries may link to Hebrew roots** (kind `root`).
3. **Strong's dictionaries are a text source now**, and the AI gets the derivation in its prompt. Source:
   `github.com/openscriptures/strongs` (`greek/strongs-greek-dictionary.js`, 5,510 derivations;
   `hebrew/strongs-hebrew-dictionary.js`, 8,670 derivations), pinned commit. The files say "Copyright Open
   Scriptures, CC-BY-SA, derived from XML"; the Strong's texts of 1890/1894 are public domain. **Treated like STEP:**
   downloaded at seed time, cached in `./temp`, never redistributed; the seed holds only facts (keys, kind,
   position). Attribution goes on the About page. The structured derivation comes **first**; Abbott-Smith
   (parentheses, hyphen heads) is the second source for entries the dictionary leaves open.
4. **Text-parse rows need no review.** They are stored `confirmed`; mistakes are fixed by improving the builder and
   re-running it, which replaces only `text-parse` rows ([05-text-parse.md](05-text-parse.md#re-runs-and-regression)).
5. **Write-back to vocab roots** only where the vocab root is missing or wrong, never over a correct or manual root,
   with a maintainer-visible report ([07-vocab.md](07-vocab.md#4-write-back-to-vocab-roots)).
6. **The tables store keys, not ids** (`G1537`, `H1254A`, the seed's format), so a STEP re-import cannot delete or
   renumber the data, **on condition that performance does not suffer**: 0034.1 measures it with `EXPLAIN ANALYZE`
   on the dev DB first. Fallback: lexicon ids with a key mirror column ([03-data-model.md](03-data-model.md#keys-and-the-fallback)).

## Plan decisions (made while writing)

- **Two tables:** links in `StrongsCompositionLinks`, the per-entry verdict (`links` / `primitive` / `foreign` /
  `unknown`) in `StrongsCompositionChecks`. Unchecked = no check row.
- **Check rows per key and status (0034.2):** `StrongsCompositionChecks` has PK (`Key`, `Status`), like the links, so a
  confirmed and a proposed verdict live side by side (an `IncludeConfirmed` AI run, a review). The public state reads
  the confirmed row only (no confirmed row = unchecked); the AI selection keeps "no check row of either status".
  Confirm moves the proposed row over the confirmed one, reject deletes the proposed row ([03-data-model.md](03-data-model.md)).
- **A component may be a form without an entry** (ἀ- privative, ἀμφί, Hebrew root letters without a verb).
- **Sources:** `text-parse` (Strong's dictionary and Abbott-Smith), `vocab`, `ai`, `human`. Priority
  `human` > confirmed `ai` > `vocab` > `text-parse` > proposed `ai`; a writer never replaces a higher source.
- **Hedged derivations** ("probably from", "perhaps") are stored with `Hedged = true` and shown as "wahrscheinlich".
- **Variants:** for a number without a letter (`G3004`), `composedOf` is the union over the match keys.
- **Order of AI work:** vocab frequency rank, then occurrences, then key ([07-vocab.md](07-vocab.md#priority)).
- **Greek ↔ Hebrew pairs** read from "of Hebrew origin (H05467)" also feed `StrongsGreekHebrewLinks` (new source
  value `strongs-dict`).

## Code findings the plan rests on

- `StepStrongsLexicon` has no key column. Key `G`/`H` + four digits + `Extra` is unique per language, and Hebrew
  and Aramaic never share one (dev DB, 2026-12-05), so `H…` is unique across both.
- `VocabRootPrefill` already resolves hyphenated Abbott-Smith headwords against the 17 proper prepositions (dev DB:
  1,025 compounds, 478 unresolved, about 226 with a non-preposition first part). Reuse it.
- `StrongsLinkRunner` replaces its table in one transaction; downloads follow `StepGithubDownloader` /
  `MaculaDownloader` (pinned commit, `commit.txt` marker in `temp/SeedData/…`).
- `AgentRuns` overloads `BibleBookId`/`FromHebRefId`/`ToHebRefId` per mode, with no FK on `BibleBookId`.
  `AgentRunManager` dispatches by `Mode`; the AgentWorker CLI's `resume` always calls `AgentRunExecutor`.

## Open questions

- Is the CC-BY-SA notice on the Open Scriptures JSON a problem even though we never redistribute it and only store
  facts derived from public-domain text? See [11-risks.md](11-risks.md).

## Decisions of 2026-12-06 (after 0034.6)

- **Precision over coverage.** Wrong data costs trust, empty values do not. The builder writes only what is certain.
- **Ambiguous component numbers** (several STEP rows for one Strong's number, for example G3624G/G3624H) stay skipped
  until the AI step (0034.9) can resolve them. No tie-break such as "first row of the number".
- **Same-word phrases** stay as built: "the same as", "a form of", "for", "contracted from", "a variation of" become
  `variantOf`; "corresponding to" and "akin to" are not written.

## Decision of 2026-12-07 (seed contents, 0.19.17)

- **The seed exports proposed rows too and says per row whether it is a proposal or confirmed** (`Status` column in `checks.csv` and `links.csv`),
  because the AI run cost real money and a fresh install should not pay for it again. This supersedes the earlier "only confirmed rows are
  exported" ([04-seed.md](04-seed.md)). An import never lets a proposal replace or touch a confirmed set; a proposal is only inserted for a key
  with neither a confirmed set nor a proposal, and a confirmed seed set that is written discards the local proposal. Old files without `Status`
  count as `confirmed`. The files carry no run id, user id, note or date; the tables have no confidence column.
