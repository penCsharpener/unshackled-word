-- Word composition of Strong's entries, "Gebildet aus" (roadmap 0034.2, docs/roadmaps/0034-word-composition/03-data-model.md).
--   StepStrongsLexicon."StrongsKey"  generated join key ('G1909', 'G20194', 'H1254A'), unique; no importer has to fill it
--   StrongsCompositionLinks          one row per part of a composition set: parent key, status, position -> component key or form, kind
--   StrongsCompositionChecks         the verdict per entry and status (links / primitive / foreign / unknown); unchecked = no confirmed row
--   StrongsDictionary                downloaded Strong's 1890/1894 entries (Open Scriptures), a cache like the STEP tables, not in the seed
--   StrongsCompositionRunItems       run report of agent mode "composition": rejected and flagged answers of one run
-- Also: run mode "composition" in AgentRuns, source 'strongs-dict' in StrongsGreekHebrewLinks.
-- The tables store Strong's keys, not StepStrongsLexicon ids, and deliberately have no foreign key to the lexicon: a STEP re-import
-- can neither delete nor renumber them (decided by measurement in 0034.1). A key missing in the lexicon is a data-quality finding.
--
-- Idempotent: safe to run again.

-- ---- StepStrongsLexicon key ---------------------------------------------------------------------------------------------------

-- Aramaic (LanguageId 1) uses 'H' like Hebrew (0). GREATEST: lpad truncates, and STEP Greek numbers go up to 21502
-- (same as C# {Number:D4}, which StatsStrongs and VocabStrongs use); measured in 0034.1.
ALTER TABLE "unshackled-word"."StepStrongsLexicon"
    ADD COLUMN IF NOT EXISTS "StrongsKey" varchar(10) GENERATED ALWAYS AS
        ((CASE WHEN "LanguageId" = 2 THEN 'G' ELSE 'H' END)
         || lpad("Number"::text, GREATEST(4, length("Number"::text)), '0')
         || COALESCE("Extra", '')) STORED;

CREATE UNIQUE INDEX IF NOT EXISTS "StepStrongsLexicon_StrongsKey_UQ" ON "unshackled-word"."StepStrongsLexicon" ("StrongsKey");

COMMENT ON COLUMN "unshackled-word"."StepStrongsLexicon"."StrongsKey" IS 'Generated Strong''s key: G/H + number padded to at least 4 digits + Extra (G1909, G20194, H1254A). Join key of the composition tables (roadmap 0034).';

-- ---- StrongsCompositionLinks --------------------------------------------------------------------------------------------------

CREATE TABLE IF NOT EXISTS "unshackled-word"."StrongsCompositionLinks"
(
    "ParentKey"     varchar(10)                      NOT NULL,
    "Status"        varchar(10)                      NOT NULL,
    "Position"      int2                             NOT NULL,
    "ComponentKey"  varchar(10)                      NULL,
    "ComponentForm" varchar(30)  COLLATE "und-x-icu" NULL,
    "Kind"          varchar(14)                      NOT NULL,
    "Hedged"        boolean                          NOT NULL DEFAULT false,
    "Source"        varchar(10)                      NOT NULL,
    "AgentRunId"    int4                             NULL,
    "UserId"        int4                             NULL,
    "UpdatedAt"     timestamptz                      NOT NULL DEFAULT now(),
    CONSTRAINT "StrongsCompositionLinks_PK" PRIMARY KEY ("ParentKey", "Status", "Position"),
    CONSTRAINT "StrongsCompositionLinks_Run_FK" FOREIGN KEY ("AgentRunId") REFERENCES "unshackled-word"."AgentRuns" ("Id") ON DELETE SET NULL,
    CONSTRAINT "StrongsCompositionLinks_User_FK" FOREIGN KEY ("UserId") REFERENCES "unshackled-word"."Users" ("Id"),
    CONSTRAINT "StrongsCompositionLinks_Status_CK" CHECK ("Status" IN ('proposed', 'confirmed')),
    CONSTRAINT "StrongsCompositionLinks_Position_CK" CHECK ("Position" >= 1),
    CONSTRAINT "StrongsCompositionLinks_Kind_CK" CHECK ("Kind" IN ('prefix', 'stem', 'compoundPart', 'derivedFrom', 'root', 'borrowedFrom', 'variantOf')),
    CONSTRAINT "StrongsCompositionLinks_Source_CK" CHECK ("Source" IN ('text-parse', 'vocab', 'ai', 'human')),
    CONSTRAINT "StrongsCompositionLinks_Component_CK" CHECK ("ComponentKey" IS NOT NULL OR "ComponentForm" IS NOT NULL),
    CONSTRAINT "StrongsCompositionLinks_Self_CK" CHECK ("ComponentKey" IS NULL OR "ComponentKey" <> "ParentKey"),
    CONSTRAINT "StrongsCompositionLinks_ParentKey_CK" CHECK ("ParentKey" ~ '^[GH][0-9]{4,5}[A-Za-z]?$'),
    CONSTRAINT "StrongsCompositionLinks_ComponentKey_CK" CHECK ("ComponentKey" IS NULL OR "ComponentKey" ~ '^[GH][0-9]{4,5}[A-Za-z]?$')
);

-- "formed from this word" lookups and the cycle check (the PK serves reads by parent)
CREATE INDEX IF NOT EXISTS "StrongsCompositionLinks_Component_idx" ON "unshackled-word"."StrongsCompositionLinks" ("ComponentKey");

COMMENT ON TABLE "unshackled-word"."StrongsCompositionLinks" IS 'Word composition (roadmap 0034): the parts a Strong''s entry is formed from. At most one confirmed and one proposed set per parent; keys, no FK to StepStrongsLexicon.';
COMMENT ON COLUMN "unshackled-word"."StrongsCompositionLinks"."ParentKey" IS 'Strong''s key of the word that is formed (G1872), StepStrongsLexicon.StrongsKey.';
COMMENT ON COLUMN "unshackled-word"."StrongsCompositionLinks"."Status" IS 'proposed | confirmed. Confirming replaces the confirmed set in one transaction.';
COMMENT ON COLUMN "unshackled-word"."StrongsCompositionLinks"."Position" IS '1-based, reading order of the parts.';
COMMENT ON COLUMN "unshackled-word"."StrongsCompositionLinks"."ComponentKey" IS 'Strong''s key of the part (G1909); NULL only when the part is a form without an entry (ComponentForm).';
COMMENT ON COLUMN "unshackled-word"."StrongsCompositionLinks"."ComponentForm" IS 'Form of a part without an entry (ἀ- privative, ἀμφί, Hebrew root letters without a verb); may accompany a key.';
COMMENT ON COLUMN "unshackled-word"."StrongsCompositionLinks"."Kind" IS 'prefix | stem | compoundPart | derivedFrom | root | borrowedFrom | variantOf (03-data-model.md, Rules).';
COMMENT ON COLUMN "unshackled-word"."StrongsCompositionLinks"."Hedged" IS 'true for "probably from" / "perhaps": shown as "wahrscheinlich".';
COMMENT ON COLUMN "unshackled-word"."StrongsCompositionLinks"."Source" IS 'text-parse | vocab | ai | human. Priority human > confirmed ai > vocab > text-parse > proposed ai; a writer never replaces a higher source.';
COMMENT ON COLUMN "unshackled-word"."StrongsCompositionLinks"."AgentRunId" IS 'Run of mode composition that wrote the row (Source ai); NULL after the run is deleted.';

-- ---- StrongsCompositionChecks -------------------------------------------------------------------------------------------------

-- One row per (Key, Status), the same status as the links it describes: a confirmed and a proposed verdict live side by side
-- (an AI run with "Geprüfte erneut prüfen" proposes beside a confirmed set). Confirm replaces the confirmed row, reject deletes the proposed one.
CREATE TABLE IF NOT EXISTS "unshackled-word"."StrongsCompositionChecks"
(
    "Key"        varchar(10) NOT NULL,
    "Status"     varchar(10) NOT NULL,
    "Outcome"    varchar(10) NOT NULL,
    "Source"     varchar(10) NOT NULL,
    "AgentRunId" int4        NULL,
    "UserId"     int4        NULL,
    "Note"       text        NULL,
    "UpdatedAt"  timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT "StrongsCompositionChecks_PK" PRIMARY KEY ("Key", "Status"),
    CONSTRAINT "StrongsCompositionChecks_Run_FK" FOREIGN KEY ("AgentRunId") REFERENCES "unshackled-word"."AgentRuns" ("Id") ON DELETE SET NULL,
    CONSTRAINT "StrongsCompositionChecks_User_FK" FOREIGN KEY ("UserId") REFERENCES "unshackled-word"."Users" ("Id"),
    CONSTRAINT "StrongsCompositionChecks_Status_CK" CHECK ("Status" IN ('proposed', 'confirmed')),
    CONSTRAINT "StrongsCompositionChecks_Outcome_CK" CHECK ("Outcome" IN ('links', 'primitive', 'foreign', 'unknown')),
    CONSTRAINT "StrongsCompositionChecks_Source_CK" CHECK ("Source" IN ('text-parse', 'vocab', 'ai', 'human')),
    CONSTRAINT "StrongsCompositionChecks_Key_CK" CHECK ("Key" ~ '^[GH][0-9]{4,5}[A-Za-z]?$')
);

CREATE INDEX IF NOT EXISTS "StrongsCompositionChecks_Outcome_idx" ON "unshackled-word"."StrongsCompositionChecks" ("Outcome", "Status");

COMMENT ON TABLE "unshackled-word"."StrongsCompositionChecks" IS 'Composition verdict per Strong''s key and status (roadmap 0034). No confirmed row = unchecked; Outcome links iff links with the same key and status exist.';
COMMENT ON COLUMN "unshackled-word"."StrongsCompositionChecks"."Key" IS 'Strong''s key of the checked entry, StepStrongsLexicon.StrongsKey; no FK.';
COMMENT ON COLUMN "unshackled-word"."StrongsCompositionChecks"."Status" IS 'proposed | confirmed, the status of the link set the row describes; a key may have one of each.';
COMMENT ON COLUMN "unshackled-word"."StrongsCompositionChecks"."Outcome" IS 'links = parts known (StrongsCompositionLinks); primitive = a primitive root/word; foreign = of foreign origin without a key; unknown = checked, nothing known.';
COMMENT ON COLUMN "unshackled-word"."StrongsCompositionChecks"."Source" IS 'text-parse | vocab | ai | human, as in StrongsCompositionLinks.';
COMMENT ON COLUMN "unshackled-word"."StrongsCompositionChecks"."Note" IS 'AI reason or maintainer note; never exported to the seed.';

-- ---- StrongsDictionary --------------------------------------------------------------------------------------------------------

CREATE TABLE IF NOT EXISTS "unshackled-word"."StrongsDictionary"
(
    "Key"        varchar(10)                      NOT NULL,
    "Lemma"      text         COLLATE "und-x-icu" NOT NULL,
    "Translit"   text                             NULL,
    "Derivation" text                             NULL,
    "StrongsDef" text                             NULL,
    "KjvDef"     text                             NULL,
    "Commit"     varchar(40)                      NOT NULL,
    CONSTRAINT "StrongsDictionary_PK" PRIMARY KEY ("Key"),
    CONSTRAINT "StrongsDictionary_Key_CK" CHECK ("Key" ~ '^[GH][0-9]{4,5}[A-Za-z]?$')
);

COMMENT ON TABLE "unshackled-word"."StrongsDictionary" IS 'Strong''s Greek and Hebrew dictionaries (1890/1894, Open Scriptures strongs repo), downloaded at seed time; cache, never part of the seed (roadmap 0034).';
COMMENT ON COLUMN "unshackled-word"."StrongsDictionary"."Key" IS 'Normalized like StepStrongsLexicon.StrongsKey: G/H + number padded to 4 digits (G1521, H0001).';
COMMENT ON COLUMN "unshackled-word"."StrongsDictionary"."Derivation" IS 'The structured derivation ("from G1909 and G2476"), first text source of the composition pre-fill.';
COMMENT ON COLUMN "unshackled-word"."StrongsDictionary"."Commit" IS 'Pinned commit of the downloaded files; the import replaces the rows when it changes.';

-- ---- StrongsCompositionRunItems -----------------------------------------------------------------------------------------------

CREATE TABLE IF NOT EXISTS "unshackled-word"."StrongsCompositionRunItems"
(
    "Id"         serial4     NOT NULL,
    "AgentRunId" int4        NOT NULL,
    "Key"        varchar(10) NOT NULL,
    "Kind"       varchar(10) NOT NULL,
    "Reason"     text        NOT NULL,
    "Answer"     text        NULL,
    "CreatedAt"  timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT "StrongsCompositionRunItems_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "StrongsCompositionRunItems_Run_FK" FOREIGN KEY ("AgentRunId") REFERENCES "unshackled-word"."AgentRuns" ("Id") ON DELETE CASCADE,
    CONSTRAINT "StrongsCompositionRunItems_Kind_CK" CHECK ("Kind" IN ('rejected', 'flagged')),
    CONSTRAINT "StrongsCompositionRunItems_Key_CK" CHECK ("Key" ~ '^[GH][0-9]{4,5}[A-Za-z]?$'),
    CONSTRAINT "StrongsCompositionRunItems_Run_Key_UQ" UNIQUE ("AgentRunId", "Key")
);

COMMENT ON TABLE "unshackled-word"."StrongsCompositionRunItems" IS 'Run report of mode composition (roadmap 0034): rejected and flagged entries of one run. Accepted answers are the proposed rows with this AgentRunId.';
COMMENT ON COLUMN "unshackled-word"."StrongsCompositionRunItems"."Kind" IS 'rejected = validator rule broken after the retry; flagged = confidence low or disagreement with a confirmed set (nothing written).';
COMMENT ON COLUMN "unshackled-word"."StrongsCompositionRunItems"."Answer" IS 'The model answer as short text, for the maintainer.';

-- ---- AgentRuns mode -----------------------------------------------------------------------------------------------------------

ALTER TABLE "unshackled-word"."AgentRuns"
    DROP CONSTRAINT IF EXISTS "AgentRuns_Mode_CK";

ALTER TABLE "unshackled-word"."AgentRuns"
    ADD CONSTRAINT "AgentRuns_Mode_CK" CHECK ("Mode" IN ('fill-open', 'redo', 'lemma', 'vocab-form', 'lxx-tag', 'vocab-root', 'composition'));

COMMENT ON COLUMN "unshackled-word"."AgentRuns"."Mode" IS 'fill-open = only German words without a mapping; redo = replace the existing links of the range by a proposal; lemma = links fixed, lemmas/roles/morphemes/part lemmas decided (roadmap 0018); vocab-form = dictionary forms of vocab entries (roadmap 0022.13; BibleBookId = VocabCourses.Id, From/ToHebRefId = frequency rank range); lxx-tag = lemma, Strong''s, morphology and Hebrew links of LXX words (roadmap 0028.7; From/ToHebRefId = Rahlfs BBCCCVVV range); vocab-root = roots and stripped prepositions of vocab entries (roadmap 0030.3; BibleBookId = VocabCourses.Id, From/ToHebRefId = frequency rank range); composition = word composition of Strong''s entries (roadmap 0034; BibleBookId = lexicon LanguageId, From/ToHebRefId = priority rank range).';

-- ---- StrongsGreekHebrewLinks source -------------------------------------------------------------------------------------------

ALTER TABLE "unshackled-word"."StrongsGreekHebrewLinks"
    DROP CONSTRAINT IF EXISTS "StrongsGreekHebrewLinks_Source_CK";

ALTER TABLE "unshackled-word"."StrongsGreekHebrewLinks"
    ADD CONSTRAINT "StrongsGreekHebrewLinks_Source_CK" CHECK ("Source" IN ('hebrew-text', 'greek-text', 'both', 'strongs-dict'));

COMMENT ON COLUMN "unshackled-word"."StrongsGreekHebrewLinks"."Source" IS 'hebrew-text | greek-text | both: which entry''s text names the other; strongs-dict = read from "of Hebrew origin (H05467)" in the Strong''s dictionary (roadmap 0034).';
