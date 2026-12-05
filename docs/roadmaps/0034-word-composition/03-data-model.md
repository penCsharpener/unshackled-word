# 0034 · Data model

```
StepStrongsLexicon."StrongsKey" (generated, unique)  ◄── ParentKey ── StrongsCompositionLinks ── ComponentKey (NULL + ComponentForm)
        ▲                                                            Kind, Position, Hedged, Status, Source, AgentRunId, UserId, UpdatedAt
        └── Key ── StrongsCompositionChecks (one row per key and status: Outcome, Source, ...)
StrongsDictionary (downloaded Strong's 1890/1894 entries, cache like the STEP tables, not in the seed)
AgentRuns ◄── AgentRunId ── StrongsCompositionRunItems (rejected / flagged answers of one run)
```

## Migration `0063_StrongsComposition.sql` (summary; the final DDL is the script, written in 0034.2)

Idempotent, quoted PascalCase names, comments on table and columns, like `0056`/`0062`.

```sql
-- the join key, computed by Postgres, so no importer has to fill it; Aramaic (1) uses 'H' like Hebrew (0).
-- GREATEST: lpad truncates, and STEP Greek numbers go up to 21502 (same as C# {Number:D4}); measured in 0034.1
ALTER TABLE "unshackled-word"."StepStrongsLexicon"
    ADD COLUMN IF NOT EXISTS "StrongsKey" varchar(10) GENERATED ALWAYS AS
        ((CASE WHEN "LanguageId" = 2 THEN 'G' ELSE 'H' END)
         || lpad("Number"::text, GREATEST(4, length("Number"::text)), '0')
         || COALESCE("Extra", '')) STORED;
CREATE UNIQUE INDEX IF NOT EXISTS "StepStrongsLexicon_StrongsKey_UQ" ON "unshackled-word"."StepStrongsLexicon" ("StrongsKey");

CREATE TABLE IF NOT EXISTS "unshackled-word"."StrongsCompositionLinks"
(
    "ParentKey"     varchar(10)                      NOT NULL,  -- 'G1872', the word that is formed
    "Status"        varchar(10)                      NOT NULL,  -- 'proposed' | 'confirmed'
    "Position"      int2                             NOT NULL,  -- 1-based, reading order
    "ComponentKey"  varchar(10)                      NULL,      -- 'G1909'; NULL only with ComponentForm
    "ComponentForm" varchar(30)  COLLATE "und-x-icu" NULL,      -- 'ἀ-', 'ἀμφί', Hebrew root letters without a verb
    "Kind"          varchar(14)                      NOT NULL,
    "Hedged"        boolean                          NOT NULL DEFAULT false,  -- "probably from"
    "Source"        varchar(10)                      NOT NULL,
    "AgentRunId"    int4                             NULL,
    "UserId"        int4                             NULL,
    "UpdatedAt"     timestamptz                      NOT NULL DEFAULT now(),
    CONSTRAINT "StrongsCompositionLinks_PK" PRIMARY KEY ("ParentKey", "Status", "Position"),
    CONSTRAINT "StrongsCompositionLinks_Kind_CK" CHECK ("Kind" IN ('prefix', 'stem', 'compoundPart', 'derivedFrom', 'root', 'borrowedFrom', 'variantOf')),
    CONSTRAINT "StrongsCompositionLinks_Status_CK" CHECK ("Status" IN ('proposed', 'confirmed')),
    CONSTRAINT "StrongsCompositionLinks_Source_CK" CHECK ("Source" IN ('text-parse', 'vocab', 'ai', 'human')),
    CONSTRAINT "StrongsCompositionLinks_Component_CK" CHECK ("ComponentKey" IS NOT NULL OR "ComponentForm" IS NOT NULL),
    CONSTRAINT "StrongsCompositionLinks_Self_CK" CHECK ("ComponentKey" IS NULL OR "ComponentKey" <> "ParentKey"),
    CONSTRAINT "StrongsCompositionLinks_Key_CK" CHECK ("ParentKey" ~ '^[GH][0-9]{4,5}[A-Za-z]?$')
    -- FKs to AgentRuns (ON DELETE SET NULL) and Users; deliberately none to StepStrongsLexicon
);
CREATE INDEX IF NOT EXISTS "StrongsCompositionLinks_Component_idx" ON "unshackled-word"."StrongsCompositionLinks" ("ComponentKey");

CREATE TABLE IF NOT EXISTS "unshackled-word"."StrongsCompositionChecks"
(
    "Key"        varchar(10) NOT NULL,
    "Outcome"    varchar(10) NOT NULL,   -- 'links' | 'primitive' | 'foreign' | 'unknown'
    "Status"     varchar(10) NOT NULL,
    "Source"     varchar(10) NOT NULL,
    "AgentRunId" int4 NULL, "UserId" int4 NULL,
    "Note"       text        NULL,       -- AI reason or maintainer note; never exported
    "UpdatedAt"  timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT "StrongsCompositionChecks_PK" PRIMARY KEY ("Key", "Status")   -- decided in 0034.2, see below
    -- CHECKs on Status, Outcome, Source and the key pattern; FKs to AgentRuns (ON DELETE SET NULL) and Users
);
CREATE INDEX IF NOT EXISTS "StrongsCompositionChecks_Outcome_idx" ON "unshackled-word"."StrongsCompositionChecks" ("Outcome", "Status");
```

Also in 0063: `StrongsDictionary` (`Key` PK like `G1521`, `Lemma`, `Translit`, `Derivation`, `StrongsDef`, `KjvDef`,
`Commit`), `StrongsCompositionRunItems` (copy of `VocabRootRunItems` with `Key` instead of entry id),
`'composition'` in `AgentRuns_Mode_CK` (every mode of the latest definition), `'strongs-dict'` in
`StrongsGreekHebrewLinks_Source_CK`. `MigrationsHealthCheck.ExpectedMigration` = 63.

The script adds what the sketch left open: `Position >= 1`, the key pattern also on `ComponentKey`, on
`StrongsDictionary.Key` and on `StrongsCompositionRunItems.Key` (run item kinds `rejected` / `flagged`), and FKs from
links and checks to `AgentRuns` (`ON DELETE SET NULL`) and `Users`. `StrongsDictionary.Key` is normalized like the
lexicon key (`H0001`, not Open Scriptures' `H1`).

**Checks key (decided in 0034.2):** the sketch had `PRIMARY KEY ("Key")` and a `Status` column, so an entry could not
hold a confirmed and a proposed verdict at once, which the AI flow needs (an `IncludeConfirmed` run proposes beside a
confirmed set; reject deletes "the proposal and its check row" without touching the confirmed one). The PK is
**(`Key`, `Status`)**, the same shape as the links PK (`ParentKey`, `Status`, `Position`): each check row describes the
link set with its own status. Confirm replaces the confirmed row with the proposed one (and deletes the proposed row) in
the same transaction as the links; reject deletes the proposed row. **Unchecked = no confirmed row**; a proposal alone
keeps the entry unchecked for the public state.

## Keys and the fallback

Keys survive every STEP re-import: no FK, no cascade, no renumbering. A key that no longer exists in the lexicon
is a data-quality finding, not a deletion. Reads join `StepStrongsLexicon` through the unique index on the
generated `StrongsKey` (22,717 rows; one Strong's page reads a handful of rows by PK and index).

**Acceptance (0034.1):** on a copy of the dev DB with the column, index and about 15,000 link rows,
`EXPLAIN (ANALYZE, BUFFERS)` of the summary composition query (one parent, its components with lexicon and stats)
uses index scans only and stays under 5 ms; the coverage query (counts per language and outcome) stays under
200 ms. **Fallback** if not: `ParentLexiconId`/`ComponentLexiconId` int columns with FKs as primary join, plus the
key columns kept as a mirror that the seed import and a post-STEP-import hook use to re-resolve ids.

## Rules

- **Kinds.** `prefix` (ἐκ, ἀ-), `stem` (what the prefixes sit on), `compoundPart` (two or more full words),
  `derivedFrom` (one word plus suffix, reduplication), `root` (Hebrew/Aramaic root; Aramaic may point at a Hebrew
  key), `borrowedFrom` (loan from the other language, "of Hebrew origin"), `variantOf` ("a variation of").
- **Outcomes.** `primitive` ("a primitive root/word"), `foreign` ("of foreign origin" without a key), `unknown`.
- **One confirmed and one proposed set per parent**, each with its own check row (PK `Key`, `Status`). Confirming
  replaces the confirmed set and the confirmed check row in one transaction.
- **Check row ↔ links:** `Outcome = 'links'` iff links with the same status exist; every writer writes both in one
  transaction; data quality flags drift. No cycles A → B → A among confirmed sets.
