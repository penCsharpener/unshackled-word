-- AI translation of German Strong's texts (roadmap 0036.2, docs/roadmaps/0036-strongs-german-texts/01-design.md).
--   AgentRuns Mode          new mode 'strongs-german' (one entry translation on demand, or a bulk run by frequency)
--   StrongsGermanRunItems   run report: texts the validator rejected (never stored as German text), so a later run does not ask the same entry again
--
-- Idempotent: safe to run again.

ALTER TABLE "unshackled-word"."AgentRuns"
    DROP CONSTRAINT IF EXISTS "AgentRuns_Mode_CK";

ALTER TABLE "unshackled-word"."AgentRuns"
    ADD CONSTRAINT "AgentRuns_Mode_CK" CHECK ("Mode" IN ('fill-open', 'redo', 'lemma', 'vocab-form', 'lxx-tag', 'vocab-root', 'composition', 'strongs-german'));

COMMENT ON COLUMN "unshackled-word"."AgentRuns"."Mode" IS 'fill-open = only German words without a mapping; redo = replace the existing links of the range by a proposal; lemma = links fixed, lemmas/roles/morphemes/part lemmas decided (roadmap 0018); vocab-form = dictionary forms of vocab entries (roadmap 0022.13; BibleBookId = VocabCourses.Id, From/ToHebRefId = frequency rank range); lxx-tag = lemma, Strong''s, morphology and Hebrew links of LXX words (roadmap 0028.7; From/ToHebRefId = Rahlfs BBCCCVVV range); vocab-root = roots and stripped prepositions of vocab entries (roadmap 0030.3; BibleBookId = VocabCourses.Id, From/ToHebRefId = frequency rank range); composition = word composition of Strong''s entries (roadmap 0034; BibleBookId = lexicon LanguageId, From/ToHebRefId = priority rank range); strongs-german = German translation of Strong''s lexicon/dictionary texts (roadmap 0036; BibleBookId = 0, FromHebRefId = 1, ToHebRefId = entry cap).';

CREATE TABLE IF NOT EXISTS "unshackled-word"."StrongsGermanRunItems"
(
    "Id"         serial4     NOT NULL,
    "AgentRunId" int4        NOT NULL,
    "Key"        varchar(10) NOT NULL,
    "Kind"       varchar(12) NOT NULL,
    "Reason"     text        NOT NULL,
    "CreatedAt"  timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT "StrongsGermanRunItems_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "StrongsGermanRunItems_Run_FK" FOREIGN KEY ("AgentRunId") REFERENCES "unshackled-word"."AgentRuns" ("Id") ON DELETE CASCADE,
    CONSTRAINT "StrongsGermanRunItems_Kind_CK" CHECK ("Kind" IN ('lexicon', 'derivation', 'strongsDef')),
    CONSTRAINT "StrongsGermanRunItems_Key_CK" CHECK ("Key" ~ '^[GH][0-9]{4,5}[A-Za-z]?$'),
    CONSTRAINT "StrongsGermanRunItems_Run_Key_Kind_UQ" UNIQUE ("AgentRunId", "Key", "Kind")
);

CREATE INDEX IF NOT EXISTS "StrongsGermanRunItems_Key_idx" ON "unshackled-word"."StrongsGermanRunItems" ("Key");

COMMENT ON TABLE "unshackled-word"."StrongsGermanRunItems" IS 'Run report of mode strongs-german (roadmap 0036.2): texts the validator rejected after the second call. Accepted answers are the proposed StrongsGermanTexts rows with this AgentRunId.';
COMMENT ON COLUMN "unshackled-word"."StrongsGermanRunItems"."Key" IS 'The lexicon key of the entry that was asked (H1254A); the dictionary kinds belong to its base key.';
COMMENT ON COLUMN "unshackled-word"."StrongsGermanRunItems"."Reason" IS 'The validator rule that was broken, or that the model left the text out.';
