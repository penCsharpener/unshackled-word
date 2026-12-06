-- German texts of Strong's entries (roadmap 0036, docs/roadmaps/0036-strongs-german-texts/01-design.md).
--   StrongsGermanTexts  German translation of the English STEP lexicon text and of the Open Scriptures dictionary parts, one row per
--                       Strong's key, kind and status (at most one approved and one proposed text per key and kind)
-- Keys, not ids, and no foreign key to StepStrongsLexicon or StrongsDictionary (as the composition tables of migration 0063): a STEP or
-- dictionary re-import can neither delete nor renumber them. Kind lexicon uses StepStrongsLexicon."StrongsKey" (H1254A); the dictionary
-- kinds use StrongsDictionary."Key", the base number without a letter (H1254).
--
-- Idempotent: safe to run again.

CREATE TABLE IF NOT EXISTS "unshackled-word"."StrongsGermanTexts"
(
    "Key"        varchar(10)                      NOT NULL,
    "Kind"       varchar(12)                      NOT NULL,
    "Status"     varchar(10)                      NOT NULL,
    "Text"       text         COLLATE "und-x-icu" NOT NULL,
    "Source"     varchar(10)                      NOT NULL,
    "SourceHash" varchar(64)                      NULL,
    "Model"      varchar(100)                     NULL,
    "AgentRunId" int4                             NULL,
    "UserId"     int4                             NULL,
    "UpdatedAt"  timestamptz                      NOT NULL DEFAULT now(),
    CONSTRAINT "StrongsGermanTexts_PK" PRIMARY KEY ("Key", "Kind", "Status"),
    CONSTRAINT "StrongsGermanTexts_Run_FK" FOREIGN KEY ("AgentRunId") REFERENCES "unshackled-word"."AgentRuns" ("Id") ON DELETE SET NULL,
    CONSTRAINT "StrongsGermanTexts_User_FK" FOREIGN KEY ("UserId") REFERENCES "unshackled-word"."Users" ("Id"),
    CONSTRAINT "StrongsGermanTexts_Key_CK" CHECK ("Key" ~ '^[GH][0-9]{4,5}[A-Za-z]?$'),
    CONSTRAINT "StrongsGermanTexts_Kind_CK" CHECK ("Kind" IN ('lexicon', 'derivation', 'strongsDef', 'kjvDef')),
    CONSTRAINT "StrongsGermanTexts_DictionaryKey_CK" CHECK ("Kind" = 'lexicon' OR "Key" ~ '^[GH][0-9]{4,5}$'),
    CONSTRAINT "StrongsGermanTexts_Status_CK" CHECK ("Status" IN ('proposed', 'approved')),
    CONSTRAINT "StrongsGermanTexts_Source_CK" CHECK ("Source" IN ('ai', 'human')),
    CONSTRAINT "StrongsGermanTexts_Text_CK" CHECK (length(btrim("Text")) > 0 AND length("Text") <= 20000),
    CONSTRAINT "StrongsGermanTexts_SourceHash_CK" CHECK ("SourceHash" IS NULL OR "SourceHash" ~ '^[0-9a-f]{64}$')
);

-- review list of the open proposals (the PK serves reads by key)
CREATE INDEX IF NOT EXISTS "StrongsGermanTexts_Proposed_idx" ON "unshackled-word"."StrongsGermanTexts" ("Kind", "Key") WHERE "Status" = 'proposed';

-- run report and ON DELETE SET NULL of a deleted run
CREATE INDEX IF NOT EXISTS "StrongsGermanTexts_Run_idx" ON "unshackled-word"."StrongsGermanTexts" ("AgentRunId") WHERE "AgentRunId" IS NOT NULL;

COMMENT ON TABLE "unshackled-word"."StrongsGermanTexts" IS 'German texts of Strong''s entries (roadmap 0036): translations of the STEP lexicon text and the Strong''s dictionary parts. At most one approved and one proposed text per key and kind; keys, no FK.';
COMMENT ON COLUMN "unshackled-word"."StrongsGermanTexts"."Key" IS 'lexicon: StepStrongsLexicon.StrongsKey (H1254A); derivation, strongsDef, kjvDef: StrongsDictionary.Key (H1254, no letter).';
COMMENT ON COLUMN "unshackled-word"."StrongsGermanTexts"."Kind" IS 'lexicon = STEP lexicon text (StepStrongsLexicon.Lexicon); derivation, strongsDef, kjvDef = the parts of the Open Scriptures Strong''s dictionary.';
COMMENT ON COLUMN "unshackled-word"."StrongsGermanTexts"."Status" IS 'proposed | approved. Display: approved = German only; proposed only = English and German (marked); none = English. Proposals are shown to maintainers only.';
COMMENT ON COLUMN "unshackled-word"."StrongsGermanTexts"."Text" IS 'Plain German text, no markup.';
COMMENT ON COLUMN "unshackled-word"."StrongsGermanTexts"."Source" IS 'ai = written by a translation run (an approved AI text keeps ai); human = written or edited by a maintainer.';
COMMENT ON COLUMN "unshackled-word"."StrongsGermanTexts"."SourceHash" IS 'SHA-256 (lower-case hex) of the raw English source value the text was translated from; differs from the current value = translation outdated.';
COMMENT ON COLUMN "unshackled-word"."StrongsGermanTexts"."Model" IS 'AI model of the translation (Source ai); kept when the run is deleted. Never exported to the seed.';
COMMENT ON COLUMN "unshackled-word"."StrongsGermanTexts"."AgentRunId" IS 'Translation run that wrote the row; NULL after the run is deleted and for imported rows.';
COMMENT ON COLUMN "unshackled-word"."StrongsGermanTexts"."UserId" IS 'Maintainer who approved or edited the text; NULL for AI proposals and imported rows.';
