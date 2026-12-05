# 0034 · Text pre-fill (no AI)

Two text sources, in this order. Everything here is stored `confirmed`, Source `text-parse`, no review
([02-decisions.md](02-decisions.md), decision 4). Coverage numbers are measured in 0034.7, not guessed here.

## Source 1: Strong's dictionaries (Open Scriptures)

`github.com/openscriptures/strongs` at a pinned commit:
`greek/strongs-greek-dictionary.js` (5,510 entries with a derivation) and `hebrew/strongs-hebrew-dictionary.js`
(8,670). Each file is a JS header comment plus `var strongsGreekDictionary = {…};`; an entry looks like
`"G1521":{"lemma":"εἰσάγω","translit":"eiságō","kjv_def":"…","derivation":"from G1519 (εἰς) and G71 (ἄγω);","strongs_def":"…"}`.

- **`StrongsDictionaryDownloader`** (`UnshackledWord.Seeding/OpenScriptures`, shape of `MaculaDownloader`): raw
  URLs, pinned commit in settings, cache in `temp/SeedData/OpenScriptures/<commit>/`, `commit.txt` marker.
- **`StrongsDictionaryParser`** (pure): strip the header comment, `var … =` and the trailing `;`, parse with
  `System.Text.Json`, normalise keys to four digits (`G71` → `G0071`, `H05467` → `H5467`). The importer
  fills `StrongsDictionary` (replaced when the commit changed). The AI package reads it too.

### Derivation phrases → rows

| Phrase | Result |
|---|---|
| `from G1519 (εἰς) and G71 (ἄγω)` | first part a preposition/prefix of the [table](#prefix-table) → `prefix` + `stem`; else `compoundPart` for each |
| `from G1085 (γένος)` | `derivedFrom` |
| `by reduplication from X`, `neuter of X` | `derivedFrom` |
| `neuter of a compound of X and Y` | `compoundPart` X, Y |
| `from the same as H5469 (…)` | copy the components of H5469 (second pass); none known → left open for the AI |
| `a variation of H4757` | `variantOf` |
| `of Hebrew origin (H05467)` in Greek, Greek numbers in Hebrew | `borrowedFrom`; also a `strongs-dict` pair for `StrongsGreekHebrewLinks` |
| `a primitive root;`, `a primitive word` | check `primitive` |
| `of foreign origin;` without a number | check `foreign` |
| `from an unused root meaning …` | nothing written; the phrase goes into the AI package |
| `probably from`, `perhaps from`, `apparently` | as above with `Hedged = true` |
| anything else | nothing written; listed in the report as unparsed |

### Plain Strong's number → STEP key

Strong's numbers carry no STEP `Extra` letter (STEP: `H1004A`, `G2384G`). Rule, both for the parent and the
component:

1. Rows of the language with that number: exactly one → that key.
2. Several: those whose `OriginalWordNoDiacritics` equals the Strong's lemma (or, for a component, the word in the
   parentheses) after `VocabText.Normalize`; exactly one → that key.
3. Still several: the row without `Extra`, if there is exactly one.
4. Parent side only: if all remaining rows have the same normalized spelling, the derivation applies to all of
   them (H1254A and H1254B are both בָּרָא).
5. Otherwise **ambiguous**: nothing written, the candidates go to the AI package and the report.

## Source 2: Abbott-Smith text (Greek, for entries the dictionary leaves open)

| Case | Shape | Dev DB count |
|---|---|---|
| (a) derivation | segment between the first two `<BR />` that is only a parenthesis `(γένος)` | 575: 438 unique, 31 homographs, 106 unresolved |
| (b) hyphen head | `<b>ἐπ-ανα-μιμνήσκω</b>` | 1,662: last part its own entry for 1,103 |
| (c) other head-line parentheses | variants, "cf.", manuscript notes | skipped |

(a) takes only Greek words that match an entry (`ἁδρός, thick, well-grown`, `ἀ- copul., δελφύς`). (b) reuses
`VocabRootPrefill.Headword` and its preposition forms (`εἰσ-` → εἰς, `ἀφ-` → ἀπό, `συμ-` → σύν); parts before the
last are `prefix` (or `compoundPart` when a full word), the last is `stem`. Matching is accent-insensitive with final
sigma folded; homographs are ambiguous as above. Source 2 only fills entries without a source-1 result; where both
exist and disagree, source 1 wins and the report lists the pair.

## Prefix table

A closed list next to `VocabRootPrefill`'s preposition table, with key or form, shared by builder, AI validator and
editor picker. 0034.6 checks each candidate against the lexicon: ἀ-/ἀν- (form only), εὐ-, δυσ-, ἀρχι-, ἡμι-,
ἀμφί (form only), νη-. Unclear ones stay out.

## Code

`UnshackledWord.Seeding/Derived/StrongsCompositionBuilder` (pure): lexicon rows + dictionary rows → `Links`,
`Checks`, `Ambiguous`, `Unparsed`, `Disagreements`. `StrongsCompositionRunner` (step `strongs-composition`) writes
them. SeedDb verb `composition-parse [--dry-run]` writes `temp/composition/parse-report.tsv`.

## Re-runs and regression

- The runner (setup step, SeedDb verb, Wartung button "Text neu auswerten") deletes and re-inserts **only**
  `text-parse` rows and checks, and only for keys without a `vocab`, `ai` or `human` set; one transaction.
- The report compares with the previous run's rows: added, removed, changed per key, so a builder change is
  visible before it is committed.
- **Golden pairs:** `tests/UnshackledWord.Tooling.SeedDb.Tests/Seeding/composition-golden.csv`, about 150
  hand-checked keys (every phrase type, homographs, Hebrew and Aramaic, hyphen heads) with the expected parts, keys only (no
  dictionary or lexicon text in the repo). A test runs the builder over the cached downloads in `temp/` and the dev
  DB lexicon (skipped when the cache is missing); unit tests use short hand-written phrases. Every algorithm change
  must keep all pairs green.
  Corrections found in review become new golden pairs.
