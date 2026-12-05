# 0034 · Goal

## What is missing

The Strong's page (`/bible/strongs/:strongsNumber`, `components/StrongsStatsHeader.tsx`) has a section
"Gebildet aus" that only shows the stub `EmptyState variant="comingSoon"` with "Die Wortbildung wird noch
aufbereitet …". The summary endpoint `api/elberfelder/strongsSummary/strongs/{strongs}` never returns
`composedOf` (design draft `docs/drafts/strongs-stats-design.md`, open question 2).

The STEP lexicon (`StepStrongsLexicon`) has 11,035 Greek (LanguageId 2), 11,013 Hebrew (0) and 669 Aramaic (1)
entries. None of them has word-formation data in our database. What exists nearby:

- Greek Abbott-Smith text: 575 parenthesised derivations `(γένος)` and 1,662 hyphenated headwords
  (`ἐπ-ανα-μιμνήσκω`), see [05-text-parse.md](05-text-parse.md).
- Vocab roots (roadmap 0030): 1,977 roots and 2,538 word rows in the repo seed (prefixes + root per Strong's key).
- Hebrew/Aramaic: no usable derivation text in the STEP lexicon.
- Not yet downloaded: the Strong's dictionaries of Open Scriptures with structured derivations ("from G1519 and
  G71"): 5,510 Greek and 8,670 Hebrew entries ([05-text-parse.md](05-text-parse.md)).

## End state

- Every lexicon entry is in one of five states: **unchecked**, **links** (formed from one or more entries),
  **primitive** (a basic word), **foreign** (of foreign origin), **unknown** (checked, no source says anything).
  Checked entries are never sent to the AI again unless a maintainer asks for it.
- A link names the component by Strong's key, its kind, position, status (`proposed` / `confirmed`) and source
  (`text-parse`, `vocab`, `ai`, `human`); keys survive a STEP re-import.
- The text pre-fill (Strong's dictionaries first, Abbott-Smith second) runs as a derived setup step on every fresh
  seed; vocab roots feed it where loaded, and confirmed data fills missing vocab roots;
  the existing agent worker fills the rest as proposals that a maintainer reviews on Wartung.
- The Strong's page lists the confirmed components, each linked to its Strong's page, with kind label and
  "{{count}} Mal in {{verses}} Versen". Maintainers edit and review there and on Wartung, and see coverage.
- Confirmed and checked data ship in the CC0 repo seed (`assets/seed/composition/`), keyed by Strong's key.

## Out of scope

- Deeper etymology than one level (ἐπαναμιμνήσκω → ἐπί, ἀνά, μιμνήσκω; not μιμνήσκω → μνάομαι).
- The reverse list ("Wörter mit diesem Bestandteil") on the Strong's page; the data allows it, a later row.
- Cognates across languages (Greek ↔ Hebrew is `StrongsGreekHebrewLinks`, migration 0062).
- Overwriting correct or manual vocab roots ([07-vocab.md](07-vocab.md#4-write-back-to-vocab-roots)).
