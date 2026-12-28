# 0043 · Matching and model

## Columns

Migration `0087_MaculaLxxEquivalents.sql`, idempotent, with `COMMENT ON` for every column:

```sql
ALTER TABLE "unshackled-word"."MaculaHebrewTokens"
    ADD COLUMN IF NOT EXISTS "LxxSourceForm"    varchar(100) NULL   -- column greek as delivered; only for matching, never returned by the API
  , ADD COLUMN IF NOT EXISTS "LxxSourceStrongs" varchar(20)  NULL   -- column greekstrong as delivered
  , ADD COLUMN IF NOT EXISTS "LxxForm"          varchar(100) NULL   -- derived: Swete's spelling without punctuation; NULL = nothing certain
  , ADD COLUMN IF NOT EXISTS "LxxStrongs"       varchar(20)  NULL   -- derived: STEP lemma number (G0746); NULL = unknown
  , ADD COLUMN IF NOT EXISTS "LxxWordId"        int4         NULL   -- derived: set only for level "word"
        CONSTRAINT "MaculaHebrewTokens_LxxWord_FK" REFERENCES "unshackled-word"."LxxWords" ("Id") ON DELETE SET NULL;
-- partial indexes (NOT NULL) on "LxxWordId" and "LxxStrongs"

ALTER TABLE "unshackled-word"."MaculaImports"
    ADD COLUMN IF NOT EXISTS "ColumnsVersion" int2 NOT NULL DEFAULT 1;
```

The level is not a column: `LxxWordId` set = `word`, only `LxxForm` set = `form`, both NULL = nothing.

The API derives nothing from the two source columns. If the licence question goes the wrong way, clearing these five columns removes the data.

## Reload without a new commit

- `MaculaImporter` has a constant per language for the columns it reads (Hebrew 2, Greek 1). It compares the constant with `MaculaImports.ColumnsVersion`.
- **Commit changed:** full reload as today, now with the two source columns.
- **Same commit, lower `ColumnsVersion`:** download without the trees, `UPDATE` the two source columns by `Id` in batches, set `ColumnsVersion`, all in one transaction. Heads, labels and `StepWordId` stay as they are.
- If the number of updated rows differs from `TokenCount`, the transaction is rolled back with an error.
- The step `macula` is re-runnable, so an existing installation needs one click in "Ersteinrichtung" or one CLI call. Nothing starts by itself.

## Matching rule

Pure class `LxxEquivalentMatcher` (`Application/Features/Lxx`), one verse at a time.

1. **Verse.** `StepWordId` → `StepHebrewWords.LxxRefId` → all `LxxVerses` with this `LxxRefId` (`one`, `split`, `merged`). Additions have no `LxxRefId` and take no part. Daniel: `TextForm = 'og'` only.
2. **Cells that count.** Only Greek letters, accents and the elision mark, with at least one letter. Everything with another sign is dropped, including two words in one cell (`ἐν|ἐμοί`).
3. **Key.** No accents or breathings, lower case, ς = σ, ξ = χ, no punctuation. Used for comparison only.
4. **Level `word`.** The key occurs exactly once in the Swete verse and exactly once among the MACULA cells of this verse. Sets `LxxWordId` and `LxxForm`.
5. **Level `form`.** The key occurs at least as often in Swete as in MACULA, and all Swete words with this key have the same spelling apart from acute/grave, capitals and punctuation. Sets `LxxForm` only. Which of the words it is stays open; we do **not** assign by order.
6. **Otherwise** both stay NULL.
7. **Article** (0043.3). If the Swete word found by rule 4 or 5 is a form of the article ὁ and the Hebrew morpheme is not the definite article (MACULA `class` = `art`), both stay NULL. The cell still counts in rules 4 and 5. The τ forms are the article whatever their accent; ὁ, ἡ, οἱ, αἱ only with rough breathing and without accent, so the relatives ὅ, ἥ, οἵ, αἵ as well as ἤ and ᾗ are not touched. This drops 10,689 cells, among them the τῷ/τοῦ of a לְ that hides a Hebrew article.

Totals with all rules: 244,665 `word`, 90,157 `form` ([02a](02a-measurements.md#after-the-article-rule-and-the-import-00433)).

If two different Swete words share a key only because of ξ = χ, rule 5 drops them, because their spellings differ.

**Strong's number.** `LxxStrongs` is set only together with `LxxForm`: `greekstrong` in STEP form (`G0746`). Old numbers of inflected forms are mapped to the lemma by a small table in code, `LxxStrongsFormNumbers`. Its candidates come from the report of 0043.2 and every row is checked by hand. A number neither in TBESG nor in this table gives NULL.

**When.** `LxxEquivalentService.MatchAllAsync` runs book by book, writes only changed rows and does nothing when tokens, LXX text or the Strong's lexicon are missing. It is called wherever `MaculaAlignmentService.AlignAllAsync` is called today (MACULA import, STEP import, `syntax-check`) after `LxxTextImporter` and after `StepDataStrongsImporter` (which fills `StepStrongsLexicon`; without it `LxxStrongs` would depend on the import order).

## Precedence at read time

Applied in one place, `LxxEquivalentResolver`, used by every endpoint:

1. If the Hebrew word or the LXX word has a confirmed `LxxHebrewLinks` row, use the confirmed links and drop MACULA for both words.
2. If the LXX word has a confirmed tag, its Strong's number replaces `LxxStrongs`.
3. Otherwise use the MACULA columns.
