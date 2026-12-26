-- Seed of the own speaker layer (roadmap 0041.9, docs/roadmaps/0041-speaker-colors/03b-seed.md). An import has no user.
--   Speakers         "AppCreated" marks speakers created in the app, here or in the installation that exported them; "CreatedByUserId" is NULL after an import
--   SpeakerRunItems  a decided item needs its time, no longer its user
--   SpeakerTagAudit  action tags_imported
--
-- Idempotent: safe to run again.

ALTER TABLE "unshackled-word"."Speakers"
    ADD COLUMN IF NOT EXISTS "AppCreated" bool NOT NULL DEFAULT false;

UPDATE "unshackled-word"."Speakers"
SET "AppCreated" = true
WHERE 1=1
    AND "CreatedByUserId" IS NOT NULL
    AND NOT "AppCreated";

ALTER TABLE "unshackled-word"."SpeakerRunItems" DROP CONSTRAINT IF EXISTS "SpeakerRunItems_Decided_CK";

ALTER TABLE "unshackled-word"."SpeakerRunItems"
    ADD CONSTRAINT "SpeakerRunItems_Decided_CK" CHECK (COALESCE("State" IN ('accepted', 'changed', 'rejected'), FALSE)
        = ("DecidedByUserId" IS NOT NULL OR "DecidedAt" IS NOT NULL));

ALTER TABLE "unshackled-word"."SpeakerTagAudit" DROP CONSTRAINT IF EXISTS "SpeakerTagAudit_Action_CK";

ALTER TABLE "unshackled-word"."SpeakerTagAudit"
    ADD CONSTRAINT "SpeakerTagAudit_Action_CK" CHECK ("Action" IN ('tags_set', 'tags_reset', 'speaker_created', 'proposal_accepted', 'ai_accepted', 'tags_imported'));

COMMENT ON COLUMN "unshackled-word"."Speakers"."AppCreated" IS 'Created in the app (here or before a seed import); the setup step "speakers" never changes such a speaker.';
COMMENT ON COLUMN "unshackled-word"."Speakers"."CreatedByUserId" IS 'Who created the speaker here; NULL for speakers of the seed files and for imported ones.';
