-- AI mode "speaker-tag" (roadmap 0041.8a, docs/roadmaps/0041-speaker-colors/05b-ai-review.md).
--   SpeakerTagRuns      selection of a run, beside its "AgentRuns" row
--   SpeakerRunPassages  the plan of a run, written at the start: progress, resume, calibration result
--   SpeakerRunItems     one row per answered speech with reason, words and decision; "unknown" and "invalid" exist only here
--
-- Idempotent: safe to run again.

CREATE TABLE IF NOT EXISTS "unshackled-word"."SpeakerTagRuns"
(
    "AgentRunId"  int4        NOT NULL,
    "Selection"   varchar(11) NOT NULL,
    "BibleBookId" int4        NULL,              -- NULL = whole Bible
    CONSTRAINT "SpeakerTagRuns_PK" PRIMARY KEY ("AgentRunId"),
    CONSTRAINT "SpeakerTagRuns_Run_FK" FOREIGN KEY ("AgentRunId") REFERENCES "unshackled-word"."AgentRuns" ("Id") ON DELETE CASCADE,
    CONSTRAINT "SpeakerTagRuns_Selection_CK" CHECK ("Selection" IN ('gaps', 'uncertain', 'range', 'calibration'))
);

-- the plan of a run, written at the start: progress, resume, calibration result
CREATE TABLE IF NOT EXISTS "unshackled-word"."SpeakerRunPassages"
(
    "Id"          int4         GENERATED ALWAYS AS IDENTITY,
    "AgentRunId"  int4         NOT NULL,
    "Ordinal"     int4         NOT NULL,
    "BibleBookId" int4         NOT NULL,
    "Chapter"     int4         NOT NULL,         -- Elberfelder counting, as all verses here
    "FromVerse"   int4         NOT NULL,
    "ToVerse"     int4         NOT NULL,
    "State"       varchar(8)   NOT NULL DEFAULT 'planned',
    "Problem"     varchar(300) NULL,             -- why a passage failed
    "Result"      jsonb        NULL,             -- counts; for a calibration also the differences
    CONSTRAINT "SpeakerRunPassages_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "SpeakerRunPassages_UQ" UNIQUE ("AgentRunId", "Ordinal"),
    CONSTRAINT "SpeakerRunPassages_Run_FK" FOREIGN KEY ("AgentRunId") REFERENCES "unshackled-word"."AgentRuns" ("Id") ON DELETE CASCADE,
    CONSTRAINT "SpeakerRunPassages_State_CK" CHECK ("State" IN ('planned', 'answered', 'failed')),
    CONSTRAINT "SpeakerRunPassages_Verses_CK" CHECK ("FromVerse" <= "ToVerse")
);

CREATE TABLE IF NOT EXISTS "unshackled-word"."SpeakerRunItems"
(
    "Id"              int4         GENERATED ALWAYS AS IDENTITY,
    "AgentRunId"      int4         NULL,         -- NULL = imported from the seed (0041.9)
    "BibleBookId"     int4         NOT NULL,
    "Chapter"         int4         NOT NULL,
    "FirstVerse"      int4         NOT NULL,
    "Kind"            varchar(8)   NOT NULL,     -- speaker | narrator | unknown | invalid
    "SpeakerId"       int4         NULL,         -- what the AI proposed
    "Name"            varchar(80)  NULL,         -- unknown: who it is, when not in the list
    "Confidence"      varchar(4)   NULL,
    "Reason"          varchar(200) NULL,         -- of the AI; invalid: what the validator refused
    "Words"           jsonb        NOT NULL,     -- SpeakerProposalWord[], as in SpeakerTagProposals
    "BaseHash"        char(64)     NOT NULL,     -- SpeakerProposalRules.BaseHash over these words
    "State"           varchar(10)  NULL,         -- NULL for unknown and invalid
    "FinalSpeakerId"  int4         NULL,         -- state changed: the maintainer's speaker, NULL = narrator
    "DecidedByUserId" int4         NULL,
    "DecidedAt"       timestamptz  NULL,
    "CreatedAt"       timestamptz  NOT NULL DEFAULT now(),
    CONSTRAINT "SpeakerRunItems_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "SpeakerRunItems_Run_FK" FOREIGN KEY ("AgentRunId") REFERENCES "unshackled-word"."AgentRuns" ("Id") ON DELETE SET NULL,
    CONSTRAINT "SpeakerRunItems_Speakers_FK" FOREIGN KEY ("SpeakerId") REFERENCES "unshackled-word"."Speakers" ("Id"),
    CONSTRAINT "SpeakerRunItems_FinalSpeakers_FK" FOREIGN KEY ("FinalSpeakerId") REFERENCES "unshackled-word"."Speakers" ("Id"),
    CONSTRAINT "SpeakerRunItems_DecidedBy_FK" FOREIGN KEY ("DecidedByUserId") REFERENCES "unshackled-word"."Users" ("Id"),
    CONSTRAINT "SpeakerRunItems_Kind_CK" CHECK ("Kind" IN ('speaker', 'narrator', 'unknown', 'invalid')),
    CONSTRAINT "SpeakerRunItems_Speaker_CK" CHECK (("Kind" = 'speaker') = ("SpeakerId" IS NOT NULL)),
    CONSTRAINT "SpeakerRunItems_Confidence_CK" CHECK ("Confidence" IN ('high', 'low')),
    CONSTRAINT "SpeakerRunItems_State_CK" CHECK (("Kind" IN ('speaker', 'narrator')) = ("State" IS NOT NULL)
        AND "State" IN ('pending', 'accepted', 'changed', 'rejected', 'superseded')),
    CONSTRAINT "SpeakerRunItems_Decided_CK" CHECK (("State" IN ('accepted', 'changed', 'rejected')) = ("DecidedByUserId" IS NOT NULL))
);

CREATE INDEX IF NOT EXISTS "SpeakerRunItems_Review_idx" ON "unshackled-word"."SpeakerRunItems" ("State", "BibleBookId", "Chapter", "FirstVerse", "Id");
CREATE INDEX IF NOT EXISTS "SpeakerRunItems_Run_idx" ON "unshackled-word"."SpeakerRunItems" ("AgentRunId");

ALTER TABLE "unshackled-word"."SpeakerWordTags" DROP CONSTRAINT IF EXISTS "SpeakerWordTags_Run_FK";
ALTER TABLE "unshackled-word"."SpeakerWordTags"
    ADD CONSTRAINT "SpeakerWordTags_Run_FK" FOREIGN KEY ("AgentRunId") REFERENCES "unshackled-word"."AgentRuns" ("Id") ON DELETE SET NULL;

ALTER TABLE "unshackled-word"."SpeakerTagAudit" DROP CONSTRAINT IF EXISTS "SpeakerTagAudit_Action_CK";
ALTER TABLE "unshackled-word"."SpeakerTagAudit"
    ADD CONSTRAINT "SpeakerTagAudit_Action_CK" CHECK ("Action" IN ('tags_set', 'tags_reset', 'speaker_created', 'proposal_accepted', 'ai_accepted'));

ALTER TABLE "unshackled-word"."AgentRuns" DROP CONSTRAINT IF EXISTS "AgentRuns_Mode_CK";
ALTER TABLE "unshackled-word"."AgentRuns"
    ADD CONSTRAINT "AgentRuns_Mode_CK" CHECK ("Mode" IN ('fill-open', 'redo', 'lemma', 'vocab-form', 'lxx-tag', 'vocab-root', 'composition', 'strongs-german', 'form-gloss', 'form-fill', 'speaker-tag'));

COMMENT ON TABLE "unshackled-word"."SpeakerTagRuns" IS 'Selection of an AI run of mode speaker-tag (roadmap 0041.8): gaps, uncertain, range or calibration; BibleBookId NULL = whole Bible.';
COMMENT ON TABLE "unshackled-word"."SpeakerRunPassages" IS 'Passages of a speaker-tag run in Elberfelder counting, stored at its start: planned, answered or failed (roadmap 0041.8).';
COMMENT ON TABLE "unshackled-word"."SpeakerRunItems" IS 'Answered speeches of speaker-tag runs with reason, confidence, words and decision; a pending item has proposed rows in SpeakerWordTags (roadmap 0041.8).';

COMMENT ON COLUMN "unshackled-word"."AgentRuns"."Mode" IS 'fill-open = only German words without a mapping; redo = replace the existing links of the range by a proposal; lemma = links fixed, lemmas/roles/morphemes/part lemmas decided (roadmap 0018); vocab-form = dictionary forms of vocab entries (roadmap 0022.13; BibleBookId = VocabCourses.Id, From/ToHebRefId = frequency rank range); lxx-tag = lemma, Strong''s, morphology and Hebrew links of LXX words (roadmap 0028.7; From/ToHebRefId = Rahlfs BBCCCVVV range); vocab-root = roots and stripped prepositions of vocab entries (roadmap 0030.3; BibleBookId = VocabCourses.Id, From/ToHebRefId = frequency rank range); composition = word composition of Strong''s entries (roadmap 0034; BibleBookId = lexicon LanguageId, From/ToHebRefId = priority rank range); strongs-german = German translation of Strong''s lexicon/dictionary texts (roadmap 0036; BibleBookId = 0, FromHebRefId = 1, ToHebRefId = entry cap); form-gloss = German glosses of the Grammatik forms (roadmap 0037.7; BibleBookId = language × 100 + part of speech index (FormGlossSelection), FromHebRefId = 1, ToHebRefId = lemma group cap); form-fill = proposed added forms for empty slots of chosen tables (roadmap 0037.11; BibleBookId = language × 100 + part of speech index like form-gloss, FromHebRefId = 1, ToHebRefId = lemma group cap, table filter in LemmaFormFillRuns); speaker-tag = proposed speakers of STEP words (roadmap 0041.8; BibleBookId = book of the selection, 0 = whole Bible, From/ToHebRefId = the range, selection in SpeakerTagRuns).';

COMMENT ON COLUMN "unshackled-word"."AgentRuns"."BibleBookId" IS 'Book of the range for fill-open, redo, lemma and lxx-tag; other modes reuse it: vocab-form and vocab-root = VocabCourses.Id, composition = lexicon LanguageId, strongs-german = 0, form-gloss and form-fill = language × 100 + part of speech index (FormGlossSelection), speaker-tag = book of the selection (0 = whole Bible).';

COMMENT ON COLUMN "unshackled-word"."AgentRuns"."FromHebRefId" IS 'First verse of the range as BBCCCVVV; ToHebRefId is the last (inclusive). vocab-form, vocab-root and composition = first rank of the range; strongs-german, form-gloss and form-fill = 1. speaker-tag = the range, otherwise 1001001 or the start of the book.';

COMMENT ON COLUMN "unshackled-word"."AgentRuns"."ToHebRefId" IS 'Last verse of the range as BBCCCVVV (inclusive); vocab-form, vocab-root and composition = last rank of the range; strongs-german = entry cap; form-gloss and form-fill = lemma group cap (groups with nothing left to ask do not count); speaker-tag = the range, otherwise 66999999 or the end of the book.';

COMMENT ON COLUMN "unshackled-word"."AgentRuns"."IncludeConfirmed" IS 'Re-ask option of the mode: lxx-tag = also package units whose words all have confirmed tags (roadmap 0028.7f); vocab-root = also ask entries with a prefill row ("Vorbefüllung prüfen"); composition = also ask entries with a check row ("Geprüfte erneut prüfen"); strongs-german = also ask entries a former run had rejected; form-gloss = also ask codes a former run had rejected; form-fill = also ask slots with a rejected addition and slots an earlier run answered null. speaker-tag = "ask again": also ask words with a pending or rejected item and words answered unknown. Unused by the other modes.';
