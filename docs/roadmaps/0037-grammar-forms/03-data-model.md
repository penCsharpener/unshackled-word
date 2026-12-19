# 0037 · Data model (for review)

Three questions decide the shape: how proposed LXX forms are stored without doubling columns, whether parts of speech get their own tables, and where the paradigm layout lives.

## Alternatives

| | A · one narrow table (recommended) | B · one table per paradigm family | C · one table, keys as `jsonb` |
|---|---|---|---|
| Shape | one row per lemma group × corpus × code × spelling × status, decoded keys as nullable columns | `LemmaVerbForms` (tense, voice, mood, person, number, + case/gender for participles), `LemmaNominalForms` (case, number, gender, degree, state, suffix), `LemmaOtherForms` | one row as in A, keys in one `jsonb` column |
| Proposed LXX | extra rows (`Status`) | extra rows in each table | extra rows |
| Empty columns | many NULLs (free in Postgres: null bitmap) | few | none |
| Read one lemma | one indexed select | union of three, or three calls | one select, keys parsed in C# |
| Participles | `ParadigmGroup = 'participle'` | belong to both families: verb table needs case/gender anyway | fine |
| Rebuild | one insert path | three paths, each must agree on grouping | one path |
| Checks/filters in SQL | typed columns, `CHECK`s, simple `where "Tense" = 'aorist'` | typed | weak; `->>` everywhere |
| New key later (e.g. Hebrew suffix) | one `ALTER TABLE … ADD COLUMN` | in the one table that needs it | none |

**Why A:** the grammatical families overlap (participles are verbal and nominal, Hebrew infinitives take suffixes, pronouns have person and case), so a split by part of speech moves the overlap into code instead of removing it. Status and corpus are rows, so "confirmed vs proposed" costs no columns. The paradigm *layout* (which tables, rows, columns) is application code in `ParadigmLayoutBuilder`, so the table never has to know how a grammar book draws it. Expected size: about 27k Greek NT + 8k LXX today (≈ 30k when the LXX is tagged) + ≈ 50k Hebrew rows; a lemma has at most a few hundred.

## Option A in detail (migration 0067)

```sql
-- derived, rebuilt by GrammarFormsRebuildService; never in the repo seed
CREATE TABLE IF NOT EXISTS "unshackled-word"."LemmaFormGroups"
(
    "Id"                 int4         GENERATED ALWAYS AS IDENTITY,
    "Language"           varchar(3)   NOT NULL,   -- grc | hbo | arc
    "LemmaKey"           varchar(120) NOT NULL,   -- base Strong's + lemma: 'G3089 λύω', 'H6965 קוּם'
    "BaseStrongs"        varchar(10)  NOT NULL,   -- G3089, H6965
    "Lemma"              varchar(100) NOT NULL,
    "LemmaNoDiacritics"  varchar(100) NOT NULL,
    "Transliteration"    varchar(100) NOT NULL,
    "Gloss"              varchar(200) NOT NULL,   -- short English/German gloss for the picker
    "PartOfSpeech"       varchar(20)  NOT NULL,
    "Variants"           varchar(20)[] NOT NULL,  -- disambiguated Strong's in the group: {H6965B,H6965H,H6965I,...}
    "CountNt"            int4         NOT NULL DEFAULT 0,
    "CountOt"            int4         NOT NULL DEFAULT 0,
    "CountLxxConfirmed"  int4         NOT NULL DEFAULT 0,
    "CountLxxProposed"   int4         NOT NULL DEFAULT 0,
    CONSTRAINT "LemmaFormGroups_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "LemmaFormGroups_Key_UQ" UNIQUE ("LemmaKey"),
    CONSTRAINT "LemmaFormGroups_Language_CK" CHECK ("Language" IN ('grc', 'hbo', 'arc'))
);

CREATE TABLE IF NOT EXISTS "unshackled-word"."LemmaForms"
(
    "Id"            int4         GENERATED ALWAYS AS IDENTITY,
    "GroupId"       int4         NOT NULL,
    "Strongs"       varchar(20)  NOT NULL,   -- disambiguated: G3089, H6965I (variant filter, verse lookup)
    "Corpus"        varchar(5)   NOT NULL,   -- nt | ot | lxx | added (copied from LemmaFormAdditions)
    "Status"        varchar(9)   NOT NULL,   -- confirmed | proposed (proposed only for lxx)
    "Code"          varchar(30)  NOT NULL,   -- V-AAI-3S, Vqw3mp (Hebrew: root segment only)
    "ParadigmGroup" varchar(20)  NOT NULL,   -- finite | imperative | infinitive | participle | nominal | pronoun | article | indeclinable
    "Tense"         varchar(16)  NULL,       -- Greek tense; Hebrew conjugation goes to "HebrewForm"
    "Voice"         varchar(16)  NULL,
    "Mood"          varchar(16)  NULL,
    "Person"        varchar(2)   NULL,
    "Number"        varchar(2)   NULL,
    "Gender"        varchar(2)   NULL,
    "Case"          varchar(4)   NULL,
    "Degree"        varchar(4)   NULL,
    "Stem"          varchar(16)  NULL,       -- Hebrew binyan
    "HebrewForm"    varchar(16)  NULL,       -- perfect | imperfect | wayyiqtol | weqatal | ...
    "State"         varchar(4)   NULL,       -- absolute | construct | determined
    "Suffix"        varchar(4)   NULL,       -- pronominal suffix PGN: 3ms
    "Form"          varchar(100) NOT NULL,   -- most frequent spelling, punctuation removed
    "FormKey"       varchar(100) NOT NULL,   -- normalized: lowercase, grave→acute, no accents (Hebrew)
    "Spellings"     varchar(100)[] NOT NULL, -- other spellings with the same FormKey
    "Occurrences"   int4         NOT NULL,   -- 0 only for added
    CONSTRAINT "LemmaForms_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "LemmaForms_Group_FK" FOREIGN KEY ("GroupId") REFERENCES "unshackled-word"."LemmaFormGroups" ("Id") ON DELETE CASCADE,
    CONSTRAINT "LemmaForms_UQ" UNIQUE ("GroupId", "Strongs", "Corpus", "Status", "Code", "FormKey"),
    CONSTRAINT "LemmaForms_Corpus_CK" CHECK ("Corpus" IN ('nt', 'ot', 'lxx', 'added')),
    CONSTRAINT "LemmaForms_Status_CK" CHECK ("Status" IN ('confirmed', 'proposed')),
    CONSTRAINT "LemmaForms_ProposedLxx_CK" CHECK ("Status" = 'confirmed' OR "Corpus" = 'lxx'),
    CONSTRAINT "LemmaForms_Occurrences_CK" CHECK (("Corpus" = 'added') = ("Occurrences" = 0))
);

CREATE INDEX IF NOT EXISTS "LemmaForms_Group_idx" ON "unshackled-word"."LemmaForms" ("GroupId");
CREATE INDEX IF NOT EXISTS "LemmaFormGroups_Search_idx" ON "unshackled-word"."LemmaFormGroups" ("LemmaNoDiacritics" text_pattern_ops);

CREATE TABLE IF NOT EXISTS "unshackled-word"."LemmaFormRebuilds"
(
    "Id"          int4        GENERATED ALWAYS AS IDENTITY,
    "Scope"       varchar(20) NOT NULL,   -- all | lemma
    "LemmaKey"    varchar(120) NULL,
    "StartedAt"   timestamptz NOT NULL DEFAULT now(),
    "FinishedAt"  timestamptz NULL,
    "Groups"      int4 NULL,
    "Rows"        int4 NULL,
    "Error"       text NULL,
    CONSTRAINT "LemmaFormRebuilds_PK" PRIMARY KEY ("Id")
);
```

Key values are the stable strings of `MorphologyKey` (as in the grammar search contract); `CHECK`s on the value lists are added in the migration from that list.

## Added forms (migration 0068, content, seeded)

```sql
CREATE TABLE IF NOT EXISTS "unshackled-word"."LemmaFormAdditions"
(
    "Id"         int4         GENERATED ALWAYS AS IDENTITY,
    "LemmaKey"   varchar(120) NOT NULL,   -- no FK to the derived LemmaFormGroups: survives every rebuild
    "Strongs"    varchar(20)  NOT NULL,   -- the variant it belongs to (H6965I); for single-variant groups the key itself
    "Code"       varchar(30)  NOT NULL,   -- validated by GreekMorphologyCode / HebrewMorphologyDecoder
    "Suffix"     varchar(4)   NOT NULL DEFAULT '',
    "Form"       varchar(100) NOT NULL,
    "FormKey"    varchar(100) NOT NULL,   -- FormKeyNormalizer, as in LemmaForms
    "Source"     varchar(300) NOT NULL DEFAULT '',   -- why: 'Standardparadigma der Grammatiken'
    "UserId"     int4         NULL,       -- NULL after a seed import
    "CreatedAt"  timestamptz  NOT NULL DEFAULT now(),
    "UpdatedAt"  timestamptz  NOT NULL DEFAULT now(),
    CONSTRAINT "LemmaFormAdditions_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "LemmaFormAdditions_UQ" UNIQUE ("LemmaKey", "Code", "Suffix", "FormKey"),
    CONSTRAINT "LemmaFormAdditions_Users_FK" FOREIGN KEY ("UserId") REFERENCES "unshackled-word"."Users" ("Id"),
    CONSTRAINT "LemmaFormAdditions_Form_CK" CHECK (char_length(btrim("Form")) > 0)
);
```

Writes go through `GrammarFormAdditionService`, which refuses an addition equal to an attested row, writes the `LemmaFormAdditions` row and refreshes the group's `added` rows in `LemmaForms` in the same transaction (no full rebuild). Changes are logged in the admin log (entity `lemma-form-addition`, before/after). An optional German gloss typed in the dialog is written to `LemmaFormGlosses` as `confirmed`/`human`.

### Review status for added forms (migration 0071)

```sql
ALTER TABLE "unshackled-word"."LemmaFormAdditions"
    ADD COLUMN IF NOT EXISTS "Status"     varchar(9) NOT NULL DEFAULT 'confirmed',  -- proposed | confirmed | rejected
    ADD COLUMN IF NOT EXISTS "Origin"     varchar(5) NOT NULL DEFAULT 'human',      -- ai | human ("Source" already holds the free-text reason)
    ADD COLUMN IF NOT EXISTS "AgentRunId" int4       NULL;                          -- FK AgentRuns ON DELETE SET NULL
```

CHECKs on both value lists; `AgentRuns_Mode_CK` allows `form-fill`. Only confirmed rows are copied into `LemmaForms`; the unique key (LemmaKey, Code, Suffix, FormKey) stays, so a rejected proposal blocks the same form from being proposed again.

## German glosses (migration 0069, content, seeded)

```sql
CREATE TABLE IF NOT EXISTS "unshackled-word"."LemmaFormGlosses"
(
    "LemmaKey"   varchar(120) NOT NULL,   -- survives a rebuild of LemmaForms: no FK to the derived table
    "Code"       varchar(30)  NOT NULL,
    "Suffix"     varchar(4)   NOT NULL DEFAULT '',
    "Gloss"      varchar(200) NOT NULL,   -- 'er/sie/es löste', 'gelöst habend (Pl. m. Nom.)'
    "Status"     varchar(9)   NOT NULL,   -- proposed | confirmed
    "Source"     varchar(6)   NOT NULL,   -- ai | human
    "UserId"     int4         NULL,
    "UpdatedAt"  timestamptz  NOT NULL DEFAULT now(),
    CONSTRAINT "LemmaFormGlosses_PK" PRIMARY KEY ("LemmaKey", "Code", "Suffix")
    -- + Status/Source CHECKs, Users FK, as in LxxWordTags
);
```

## Rebuild

`GrammarFormsRebuildService` (Infrastructure/GrammarForms): one SQL group-by per source (`StepGreekWords`; `StepHebrewWords` root segment; `LxxWordTags` ⨝ `LxxWords`) returns `(Strongs, Corpus, Status, Code, Spelling, Count)`, plus the rows of `LemmaFormAdditions` as `added`; C# decodes codes through `MorphologyCodeIndex`, sets `ParadigmGroup`, `FormKey`, groups variants into `LemmaKey`, and replaces both tables' rows (`DELETE` + binary `COPY`) in one transaction under an advisory lock; readers keep seeing the old rows until the commit (no `TRUNCATE`, whose lock would block the page). The lemma refresh (`Scope = lemma`) deletes and re-inserts one group's `lxx` rows. Each run writes a `LemmaFormRebuilds` row for the status card.
