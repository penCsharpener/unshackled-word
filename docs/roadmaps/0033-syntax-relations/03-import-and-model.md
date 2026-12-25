# 0033 · Import and model

## Sources (pinned)

| Dataset | Commit | Files used |
|---|---|---|
| `Clear-Bible/macula-greek` | `8423afe47b9e8f24b7772e808af45c7159a6fe7e` | `Nestle1904/tsv/macula-greek-Nestle1904.tsv`, `Nestle1904/nodes/*.xml` (28 files, 90 MB) |
| `Clear-Bible/macula-hebrew` | `47db250bd55d0d8577f2a94fba114ef16c35b23c` | `WLC/tsv/macula-hebrew.tsv` (Git LFS, 84 MB, via `media.githubusercontent.com`), `WLC/nodes/*.xml` (930 chapter files, 721 MB) |

Settings `AppSettings:DatabaseSeeding:Macula:GreekCommit` / `HebrewCommit`, downloads to `temp/SeedData/Macula/`
with a `commit.txt` marker, as for Swete (0028).

## Tables (`0061_Macula.sql`)

One token table per language. A token is a Greek word or a Hebrew morpheme.

```sql
CREATE TABLE IF NOT EXISTS "unshackled-word"."MaculaGreekTokens"
(
    "Id"             varchar(16)   NOT NULL,   -- xml:id, n40001001001
    "BibleBookId"    int2          NOT NULL,
    "Chapter"        int2          NOT NULL,
    "Verse"          int2          NOT NULL,
    "WordNo"         int2          NOT NULL,   -- the !N of ref
    "Text"           varchar(100)  NOT NULL,
    "Class"          varchar(12)   NOT NULL,   -- noun, verb, det, pron, …
    "HeadId"         varchar(16)   NULL,       -- derived; NULL = root of its sentence
    "Relation"       varchar(16)   NOT NULL,   -- derived label code, see below
    "HeadElided"     bool          NOT NULL DEFAULT false,
    "ReferentIds"    varchar(16)[] NULL,       -- referent (Greek) / participantref (Hebrew), normalized to xml:id
    "SubjectRefIds"  varchar(16)[] NULL,       -- subjref
    "StepWordId"     int4          NULL,       -- aligned STEP word, NULL = no counterpart
    CONSTRAINT "MaculaGreekTokens_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "MaculaGreekTokens_StepWord_FK" FOREIGN KEY ("StepWordId") REFERENCES "unshackled-word"."StepGreekWords" ("Id") ON DELETE SET NULL
);
CREATE INDEX IF NOT EXISTS "MaculaGreekTokens_Verse_idx" ON "unshackled-word"."MaculaGreekTokens" ("BibleBookId", "Chapter", "Verse");
CREATE INDEX IF NOT EXISTS "MaculaGreekTokens_StepWord_idx" ON "unshackled-word"."MaculaGreekTokens" ("StepWordId");
CREATE INDEX IF NOT EXISTS "MaculaGreekTokens_Head_idx" ON "unshackled-word"."MaculaGreekTokens" ("HeadId");
```

`MaculaHebrewTokens`: same shape, FK to `StepHebrewWords`, plus `"MorphemeNo" int2` (last digit of `xml:id`).
Chapter/Verse are Hebrew versification. Table comments state "MACULA, CC BY 4.0, rebuilt by SeedDb, not in seed".

## Deriving the head (`MaculaHeadResolver`, pure)

In `nodes/*.xml` every phrase names its head child (`Head="k"`). The lexical head of a phrase is the lexical head of
that child, recursively, down to a word. For each token, its head is the lexical head of the nearest ancestor phrase
whose lexical head is not the token itself.

- **Label:** if that ancestor is a clause (`Cat="CL"`), the label is the token's clause role (the `Cat` of the
  function node between: `S`, `O`, `IO`, `O2`, `P`, `ADV`, `V`, `VC`); otherwise it comes from the phrase `Rule`
  (`DetNP` → `det`, `NPofNP` → `gen`, `NP-CL`/apposition → `appos`, `PrepNp` → `prep`, adjective rules → `attr`,
  coordination rules → `conj`, anything else → `rel`). The rule → label table lives in code with tests.
- **Elided verb** (`ClType="VerbElided"`): the clause has no lexical head. Its constituents attach to the clause's
  parent head and get `HeadElided = true`; the panel shows "(Verb ergänzt)".
- Hebrew: links between morphemes of the **same** STEP word (prefix ב → stem) are kept in the table but not shown
  as arcs; the panel shows links between words.

## Alignment (`MaculaStepAligner`, pure)

Per verse, normalized text (NFD without combining marks; Greek lower-case, final sigma → σ, punctuation removed;
Hebrew consonants only, final forms folded, without the section marks STEP appends to a word) of MACULA words vs STEP words, matched with a longest-common-subsequence
diff (the 0033.1 algorithm). Hebrew morphemes are joined per `!N` word first. Matched words write `StepWordId` on
every token of that word. Expected rates are recorded in [index.md](index.md#status-2026-11-29).
