-- Own speaker tags (roadmap 0041.6, docs/roadmaps/0041-speaker-colors/03-import-and-model.md).
--   SpeakerWordTags  our own (CC0) speaker of single STEP words; a confirmed row wins over "SpeakerSourceWords"
--   SpeakerTagAudit  append-only: every write of a tag or of a speaker (who, when, before, after)
--   Speakers         "CreatedByUserId" marks speakers created in the app; the setup step "speakers" never changes them
--
-- Words are addressed by (LxxRefId, Position, Occurrence) as in "SpeakerSourceWords", not by STEP row id, so a STEP re-import keeps the tags.
--
-- Idempotent: safe to run again.

ALTER TABLE "unshackled-word"."Speakers"
    ADD COLUMN IF NOT EXISTS "CreatedByUserId" int4 NULL CONSTRAINT "Speakers_CreatedBy_FK" REFERENCES "unshackled-word"."Users" ("Id");

CREATE TABLE IF NOT EXISTS "unshackled-word"."SpeakerWordTags"
(
    "LxxRefId"        int4        NOT NULL,
    "Position"        int4        NOT NULL,
    "Occurrence"      int2        NOT NULL,
    "Status"          varchar(9)  NOT NULL,
    "SpeakerId"       int4        NULL,
    "WordHash"        char(8)     NOT NULL,
    "Source"          varchar(5)  NOT NULL,
    "AgentRunId"      int4        NULL,
    "UpdatedByUserId" int4        NULL,
    "UpdatedAt"       timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT "SpeakerWordTags_PK" PRIMARY KEY ("LxxRefId", "Position", "Occurrence", "Status"),
    CONSTRAINT "SpeakerWordTags_Speakers_FK" FOREIGN KEY ("SpeakerId") REFERENCES "unshackled-word"."Speakers" ("Id"),
    CONSTRAINT "SpeakerWordTags_UpdatedBy_FK" FOREIGN KEY ("UpdatedByUserId") REFERENCES "unshackled-word"."Users" ("Id"),
    CONSTRAINT "SpeakerWordTags_Status_CK" CHECK ("Status" IN ('proposed', 'confirmed')),
    CONSTRAINT "SpeakerWordTags_Source_CK" CHECK ("Source" IN ('human', 'ai'))
);

CREATE TABLE IF NOT EXISTS "unshackled-word"."SpeakerTagAudit"
(
    "Id"          int4        GENERATED ALWAYS AS IDENTITY,
    "Action"      varchar(20) NOT NULL,
    "BibleBookId" int4        NULL,
    "Chapter"     int4        NULL,
    "Before"      jsonb       NULL,
    "After"       jsonb       NULL,
    "UserId"      int4        NULL,
    "CreatedAt"   timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT "SpeakerTagAudit_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "SpeakerTagAudit_Users_FK" FOREIGN KEY ("UserId") REFERENCES "unshackled-word"."Users" ("Id"),
    CONSTRAINT "SpeakerTagAudit_Action_CK" CHECK ("Action" IN ('tags_set', 'tags_reset', 'speaker_created'))
);

CREATE INDEX IF NOT EXISTS "SpeakerTagAudit_Chapter_idx" ON "unshackled-word"."SpeakerTagAudit" ("BibleBookId", "Chapter", "CreatedAt");

COMMENT ON TABLE "unshackled-word"."SpeakerWordTags" IS 'Own speaker tags per STEP word (roadmap 0041.6, CC0). A confirmed row wins over SpeakerSourceWords; proposed rows are not shown to readers.';
COMMENT ON COLUMN "unshackled-word"."SpeakerWordTags"."Occurrence" IS 'As in SpeakerSourceWords: 0, or the place among the STEP words with the same reference and position, in id order.';
COMMENT ON COLUMN "unshackled-word"."SpeakerWordTags"."SpeakerId" IS 'NULL = the narrator (nobody speaks). A word without a row has no own tag.';
COMMENT ON COLUMN "unshackled-word"."SpeakerWordTags"."WordHash" IS 'Hash of the STEP word (as in assets/seed/lxx/links.csv); a tag whose hash no longer matches is not applied.';
COMMENT ON TABLE "unshackled-word"."SpeakerTagAudit" IS 'Append-only log of speaker tag and speaker writes (roadmap 0041.6).';
COMMENT ON COLUMN "unshackled-word"."Speakers"."CreatedByUserId" IS 'Set for speakers created in the app; NULL for speakers of the seed files.';
