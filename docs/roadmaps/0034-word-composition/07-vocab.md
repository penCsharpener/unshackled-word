# 0034 · Using the vocab list

Roadmap 0022 (vocab trainer: `VocabEntries`, `VocabStrongs`, `VocabMeanings`) groups Strong's keys into entries
with a `FrequencyRank`; roadmap 0030 (vocab roots: `VocabRoots`, `VocabStrongsRoots`, view `VocabEntryRoots`,
seed `assets/seed/vocab/roots.csv` with 1,977 roots and `word-roots.csv` with 2,538 rows) adds prefixes and a
root per Strong's key. `VocabStrongs."StrongsKey"` has the same form as our seed key (`G0001G`, `H1254A`).

The vocab seed never runs at setup; it is imported from "Importe". So everything here is optional: it works when
the vocab tables have data and does nothing when they are empty.

## 1. Source: vocab roots → composition rows (`vocab`)

`VocabCompositionSync` (Infrastructure, run by a maintainer button and by the SeedDb verb `composition-from-vocab`;
also called at the end of the vocab seed import):

| `VocabStrongsRoots` row | Composition |
|---|---|
| Greek with `PrefixKeys` | `prefix` per key (positions 1..n), `stem` = root's `StrongsKey`; check `links` |
| Greek, no prefixes, root key = own key | check `primitive` only when no text-parse row says otherwise; else nothing |
| Greek, no prefixes, root key ≠ own key | `derivedFrom` = root key |
| Hebrew/Aramaic, root key = own key (verb is its own root) | check `primitive` |
| Hebrew/Aramaic, root key ≠ own key | `root` = root key |
| Hebrew root without key (`VocabRoots."StrongsKey"` NULL) | `root` with `ComponentForm` = root letters |

Status: vocab `Origin` `prefill`/`manual` → `confirmed`, `agent` → `proposed` (it was never reviewed as
composition). Source `vocab`. The [priority of sources](03-data-model.md#rules) applies: a vocab row replaces
`text-parse`, never `human` or confirmed `ai`. When vocab and text-parse disagree, the sync writes the vocab row
as `proposed` and lists the entry in its job result, so a maintainer decides. Hebrew root keys may point at Hebrew
entries for Aramaic words (decision 2).

Only the main key of a vocab entry has a root row (0030 decision). Other keys of the same entry (variants
`G3004G`/`G3004H`) get the same composition when their lexicon word has the same normalized spelling.

## 2. Candidates

For the AI package ([06-ai-mode.md](06-ai-mode.md#package-per-entry-compositionpackage-pure)): the entry's vocab
root key and, through `ParentRootId`, the parent root key are always candidates.

## 3. Prompt context

The package lists up to 8 **root siblings** (other keys with the same `VocabRootId`, most frequent first) with
their known composition, e.g. for ἐπιμαρτυρέω: μαρτυρέω, συμμαρτυρέω (σύν + μαρτυρέω), μαρτυρία. Siblings show
the model how the family is built and keep answers consistent within a family.

## Priority

The priority rank of an entry for the AI selection, computed in SQL at run start (not stored):

1. entries of a vocab course: `VocabEntries."FrequencyRank"` of the entry its key belongs to (lowest first);
2. then entries with occurrences, by occurrence count from the stats snapshot (highest first);
3. then the rest by key.

So the most used words get data first, and a run with a rank range is reproducible as long as the vocab and
the stats do not change. The run stores the range; the report lists the keys actually sent.

## 4. Write-back to vocab roots

`CompositionVocabWriteBack` (Infrastructure; preview + apply, both maintainer jobs) fills or corrects
`VocabStrongsRoots` from **confirmed** composition sets, for keys that have a `VocabStrongs` row.

**Translate** a confirmed set into the vocab shape: Greek prefix keys = `prefix` parts whose key is in the
preposition table (in order); root key = the `stem` key, or the single `derivedFrom` key when there are no prefixes.
Hebrew/Aramaic: root key = the `root` key (or the root letters of a `ComponentForm`); a `primitive` verb is its
own root. Sets with `compoundPart`, a non-preposition prefix (ἀ-), `borrowedFrom` or `variantOf` have no vocab
shape and are skipped (counted).

**Compare** with the existing vocab row of the key:

| Vocab row | Action |
|---|---|
| none | **insert** (Origin `manual` for a `human` set, `agent` for `ai`, `prefill` for `text-parse`/`vocab`) |
| same prefix keys and root key | nothing (correct) |
| differs, vocab `Origin = 'manual'` | never touched; listed as **conflict** |
| differs, composition set is `human` | **replace** (the maintainer decided on the word itself) |
| differs, any other source | not changed; listed as **conflict** for the maintainer |

A set whose source is `vocab` is never written back (it came from there). The root row (`VocabRoots`) is looked
up by root key and created like `VocabRootEditor` does when missing. Writes follow 0030 rules: no
`ContentVersion` bump, change kind `root`.

**Report:** the preview lists per key `before → after` and the action (insert / replace / conflict / skipped);
apply writes the same list into the job result, shown on the Wortbildung tab with links to `/edit/vocab/{id}` and
the Strong's page. Conflicts stay listed until one side is changed.

## Not done here

AI filling of `ParentRootId`.
