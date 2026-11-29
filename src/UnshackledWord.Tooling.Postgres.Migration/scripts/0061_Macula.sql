-- MACULA syntax data (roadmap 0033.3, docs/roadmaps/0033-syntax-relations/03-import-and-model.md).
--   MaculaGreekTokens   one row per word of macula-greek (Nestle 1904, 137,779 words).
--   MaculaHebrewTokens  one row per morpheme of macula-hebrew (WLC, 475,911 morphemes); "WordNo" groups them into words, "MorphemeNo" is the
--                       position inside the word. Chapter/Verse are Hebrew versification.
--   MaculaImports       the commit each language was last imported from; SeedDb reloads a language only when the pinned commit changed.
-- "HeadId", "Relation", "HeadElided" and "StepWordId" are computed from the downloaded data by SeedDb (roadmap 0033.4); until then "Relation" is the
-- placeholder 'rel' and the others stay NULL/false. The tables are rebuildable caches: SeedDb may truncate and reload them at any time. CC BY 4.0
-- (Biblica), downloaded, never part of the repo seed.
--
-- Idempotent: safe to run again.

CREATE TABLE IF NOT EXISTS "unshackled-word"."MaculaGreekTokens"
(
    "Id"            varchar(16)   NOT NULL,
    "BibleBookId"   int2          NOT NULL,
    "Chapter"       int2          NOT NULL,
    "Verse"         int2          NOT NULL,
    "WordNo"        int2          NOT NULL,
    "Text"          varchar(100)  NOT NULL,
    "Class"         varchar(12)   NOT NULL,
    "HeadId"        varchar(16)   NULL,
    "Relation"      varchar(16)   NOT NULL,
    "HeadElided"    bool          NOT NULL DEFAULT false,
    "ReferentIds"   varchar(16)[] NULL,
    "SubjectRefIds" varchar(16)[] NULL,
    "StepWordId"    int4          NULL,
    CONSTRAINT "MaculaGreekTokens_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "MaculaGreekTokens_StepWord_FK" FOREIGN KEY ("StepWordId") REFERENCES "unshackled-word"."StepGreekWords" ("Id") ON DELETE SET NULL
);

CREATE INDEX IF NOT EXISTS "MaculaGreekTokens_Verse_idx" ON "unshackled-word"."MaculaGreekTokens" ("BibleBookId", "Chapter", "Verse");
CREATE INDEX IF NOT EXISTS "MaculaGreekTokens_StepWord_idx" ON "unshackled-word"."MaculaGreekTokens" ("StepWordId");
CREATE INDEX IF NOT EXISTS "MaculaGreekTokens_Head_idx" ON "unshackled-word"."MaculaGreekTokens" ("HeadId");

CREATE TABLE IF NOT EXISTS "unshackled-word"."MaculaHebrewTokens"
(
    "Id"            varchar(16)   NOT NULL,
    "BibleBookId"   int2          NOT NULL,
    "Chapter"       int2          NOT NULL,
    "Verse"         int2          NOT NULL,
    "WordNo"        int2          NOT NULL,
    "MorphemeNo"    int2          NOT NULL,
    "Text"          varchar(100)  NOT NULL,
    "Class"         varchar(12)   NOT NULL,
    "HeadId"        varchar(16)   NULL,
    "Relation"      varchar(16)   NOT NULL,
    "HeadElided"    bool          NOT NULL DEFAULT false,
    "ReferentIds"   varchar(16)[] NULL,
    "SubjectRefIds" varchar(16)[] NULL,
    "StepWordId"    int4          NULL,
    CONSTRAINT "MaculaHebrewTokens_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "MaculaHebrewTokens_StepWord_FK" FOREIGN KEY ("StepWordId") REFERENCES "unshackled-word"."StepHebrewWords" ("Id") ON DELETE SET NULL
);

CREATE INDEX IF NOT EXISTS "MaculaHebrewTokens_Verse_idx" ON "unshackled-word"."MaculaHebrewTokens" ("BibleBookId", "Chapter", "Verse");
CREATE INDEX IF NOT EXISTS "MaculaHebrewTokens_StepWord_idx" ON "unshackled-word"."MaculaHebrewTokens" ("StepWordId");
CREATE INDEX IF NOT EXISTS "MaculaHebrewTokens_Head_idx" ON "unshackled-word"."MaculaHebrewTokens" ("HeadId");

CREATE TABLE IF NOT EXISTS "unshackled-word"."MaculaImports"
(
    "Language"   varchar(10)  NOT NULL,
    "Commit"     varchar(64)  NOT NULL,
    "TokenCount" int4         NOT NULL,
    "ImportedAt" timestamptz  NOT NULL DEFAULT now(),
    CONSTRAINT "MaculaImports_PK" PRIMARY KEY ("Language"),
    CONSTRAINT "MaculaImports_Language_CK" CHECK ("Language" IN ('greek', 'hebrew'))
);

COMMENT ON TABLE "unshackled-word"."MaculaGreekTokens" IS 'MACULA Greek (Nestle 1904) words with syntax relations, CC BY 4.0, rebuilt by SeedDb, not in seed (roadmap 0033).';
COMMENT ON COLUMN "unshackled-word"."MaculaGreekTokens"."Id" IS 'xml:id of the word, e.g. n40001001001 (book 40, chapter 001, verse 001, word 001).';
COMMENT ON COLUMN "unshackled-word"."MaculaGreekTokens"."WordNo" IS 'The N of ref ''MAT 1:1!N''.';
COMMENT ON COLUMN "unshackled-word"."MaculaGreekTokens"."HeadId" IS 'Derived (0033.4): the token this one depends on; NULL = root of its sentence.';
COMMENT ON COLUMN "unshackled-word"."MaculaGreekTokens"."Relation" IS 'Derived (0033.4) label code; ''rel'' until then.';
COMMENT ON COLUMN "unshackled-word"."MaculaGreekTokens"."HeadElided" IS 'Derived (0033.4): the head is an elided verb of the clause.';
COMMENT ON COLUMN "unshackled-word"."MaculaGreekTokens"."ReferentIds" IS 'Column referent of the TSV: xml:ids of the words this word refers to (any verse).';
COMMENT ON COLUMN "unshackled-word"."MaculaGreekTokens"."SubjectRefIds" IS 'Column subjref of the TSV: xml:ids of the subject of this word.';
COMMENT ON COLUMN "unshackled-word"."MaculaGreekTokens"."StepWordId" IS 'Derived (0033.4): the aligned STEP word, NULL = no counterpart.';

COMMENT ON TABLE "unshackled-word"."MaculaHebrewTokens" IS 'MACULA Hebrew (WLC) morphemes with syntax relations, CC BY 4.0, rebuilt by SeedDb, not in seed (roadmap 0033).';
COMMENT ON COLUMN "unshackled-word"."MaculaHebrewTokens"."Id" IS 'xml:id of the morpheme, e.g. o010010010011 (book 01, chapter 001, verse 001, word 001, morpheme 1); a few carry a trailing letter.';
COMMENT ON COLUMN "unshackled-word"."MaculaHebrewTokens"."Chapter" IS 'Hebrew versification (STEP Hebrew words use AltChapter/AltVerse for it).';
COMMENT ON COLUMN "unshackled-word"."MaculaHebrewTokens"."WordNo" IS 'The N of ref ''GEN 1:1!N''; morphemes of one word share it.';
COMMENT ON COLUMN "unshackled-word"."MaculaHebrewTokens"."MorphemeNo" IS 'Position of the morpheme inside its word (digit after the word number in the xml:id).';
COMMENT ON COLUMN "unshackled-word"."MaculaHebrewTokens"."HeadId" IS 'Derived (0033.4): the token this one depends on; NULL = root of its sentence.';
COMMENT ON COLUMN "unshackled-word"."MaculaHebrewTokens"."Relation" IS 'Derived (0033.4) label code; ''rel'' until then.';
COMMENT ON COLUMN "unshackled-word"."MaculaHebrewTokens"."HeadElided" IS 'Derived (0033.4): the head is an elided verb of the clause.';
COMMENT ON COLUMN "unshackled-word"."MaculaHebrewTokens"."ReferentIds" IS 'Column participantref of the TSV, normalized to xml:id (the source drops the o prefix).';
COMMENT ON COLUMN "unshackled-word"."MaculaHebrewTokens"."SubjectRefIds" IS 'Column subjref of the TSV, normalized to xml:id.';
COMMENT ON COLUMN "unshackled-word"."MaculaHebrewTokens"."StepWordId" IS 'Derived (0033.4): the aligned STEP word, NULL = no counterpart.';

COMMENT ON TABLE "unshackled-word"."MaculaImports" IS 'Commit of the MACULA repository each language was imported from; SeedDb reloads the tokens only when the pinned commit changes.';
