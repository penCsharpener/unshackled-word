-- Suggestions of users for speaker tags (roadmap 0041.7, docs/roadmaps/0041-speaker-colors/05-editing-and-ai.md), the pattern of "TskCurationProposals" (0046).
--   SpeakerTagProposals  one row per suggestion: a range of one chapter, the wanted speaker (or narrator, or "reset to the source") and the state.
--                        "BaseHash" covers the words of the range (word, source value, own tag) at the time of the suggestion: accepting is refused
--                        when it differs. "Words" is the snapshot of speakers before and after, for the review.
--   SpeakerImportBooks   the counts per book of the last import report (setup step "speaker-source"), for the review page "Offen"
-- One pending proposal per user and range ("SpeakerTagProposals_Pending_UX"): a new suggestion supersedes the earlier pending one.
-- Local data, not part of the repo seed. Also extends "SpeakerTagAudit_Action_CK" (0083) by proposal_accepted and "AdminLog_Action_CK" (0077).
--
-- Idempotent: safe to run again.

CREATE TABLE IF NOT EXISTS "unshackled-word"."SpeakerTagProposals"
(
    "Id"              int4         GENERATED ALWAYS AS IDENTITY,
    "BibleBookId"     int4         NOT NULL,
    "Chapter"         int4         NOT NULL,
    "FirstLxxRefId"   int4         NOT NULL,
    "FirstPosition"   int4         NOT NULL,
    "FirstOccurrence" int2         NOT NULL,
    "LastLxxRefId"    int4         NOT NULL,
    "LastPosition"    int4         NOT NULL,
    "LastOccurrence"  int2         NOT NULL,
    "Reset"           bool         NOT NULL DEFAULT false,
    "SpeakerId"       int4         NULL,
    "BaseHash"        char(64)     NOT NULL,
    "Words"           jsonb        NOT NULL,
    "UserId"          int4         NOT NULL,
    "CreatedAt"       timestamptz  NOT NULL DEFAULT now(),
    "State"           varchar(10)  NOT NULL DEFAULT 'pending',
    "DecidedByUserId" int4         NULL,
    "DecidedAt"       timestamptz  NULL,
    "Reason"          varchar(500) NULL,
    CONSTRAINT "SpeakerTagProposals_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "SpeakerTagProposals_Speakers_FK" FOREIGN KEY ("SpeakerId") REFERENCES "unshackled-word"."Speakers" ("Id"),
    CONSTRAINT "SpeakerTagProposals_User_FK" FOREIGN KEY ("UserId") REFERENCES "unshackled-word"."Users" ("Id"),
    CONSTRAINT "SpeakerTagProposals_DecidedBy_FK" FOREIGN KEY ("DecidedByUserId") REFERENCES "unshackled-word"."Users" ("Id"),
    CONSTRAINT "SpeakerTagProposals_Reset_CK" CHECK (NOT "Reset" OR "SpeakerId" IS NULL),
    CONSTRAINT "SpeakerTagProposals_State_CK" CHECK ("State" IN ('pending', 'accepted', 'rejected', 'superseded')),
    CONSTRAINT "SpeakerTagProposals_Decided_CK" CHECK (("State" = 'pending') = ("DecidedAt" IS NULL)),
    CONSTRAINT "SpeakerTagProposals_Reason_CK" CHECK (("State" <> 'rejected' AND "Reason" IS NULL) OR ("State" = 'rejected' AND char_length(btrim("Reason")) > 0))
);

CREATE UNIQUE INDEX IF NOT EXISTS "SpeakerTagProposals_Pending_UX" ON "unshackled-word"."SpeakerTagProposals"
    ("UserId", "BibleBookId", "FirstLxxRefId", "FirstPosition", "FirstOccurrence", "LastLxxRefId", "LastPosition", "LastOccurrence")
    WHERE "State" = 'pending';

CREATE INDEX IF NOT EXISTS "SpeakerTagProposals_User_idx" ON "unshackled-word"."SpeakerTagProposals" ("UserId", "BibleBookId", "Chapter", "CreatedAt" DESC);

-- the open passages of the review
CREATE INDEX IF NOT EXISTS "SpeakerSourceWords_Open_idx" ON "unshackled-word"."SpeakerSourceWords" ("LxxRefId", "Position", "Occurrence")
    WHERE "SpeakerId" IS NULL;

CREATE TABLE IF NOT EXISTS "unshackled-word"."SpeakerImportBooks"
(
    "BibleBookId"    int4 NOT NULL,
    "SourceWords"    int4 NOT NULL,
    "Aligned"        int4 NOT NULL,
    "WithSpeaker"    int4 NOT NULL,
    "Filled"         int4 NOT NULL,
    "Open"           int4 NOT NULL,
    "SpansKept"      int4 NOT NULL,
    "SpansCorrected" int4 NOT NULL,
    "SpansOpened"    int4 NOT NULL,
    CONSTRAINT "SpeakerImportBooks_PK" PRIMARY KEY ("BibleBookId")
);

COMMENT ON TABLE "unshackled-word"."SpeakerTagProposals" IS 'Suggested speaker tags by non-maintainers (roadmap 0041.7). Local data, not part of the repo seed.';
COMMENT ON COLUMN "unshackled-word"."SpeakerTagProposals"."SpeakerId" IS 'Wanted speaker; NULL = the narrator, or nothing when "Reset".';
COMMENT ON COLUMN "unshackled-word"."SpeakerTagProposals"."State" IS 'pending | accepted | rejected | superseded (replaced by a newer proposal of the same user, or withdrawn).';
COMMENT ON TABLE "unshackled-word"."SpeakerImportBooks" IS 'Counts per book of the last speaker import report (roadmap 0041.7).';

ALTER TABLE "unshackled-word"."SpeakerTagAudit" DROP CONSTRAINT IF EXISTS "SpeakerTagAudit_Action_CK";

ALTER TABLE "unshackled-word"."SpeakerTagAudit"
    ADD CONSTRAINT "SpeakerTagAudit_Action_CK" CHECK ("Action" IN ('tags_set', 'tags_reset', 'speaker_created', 'proposal_accepted'));

ALTER TABLE "unshackled-word"."AdminLog" DROP CONSTRAINT IF EXISTS "AdminLog_Action_CK";

ALTER TABLE "unshackled-word"."AdminLog"
    ADD CONSTRAINT "AdminLog_Action_CK" CHECK ("Action" IN (
        'user_created', 'user_updated', 'role_granted', 'role_revoked', 'user_deactivated', 'user_reactivated',
        'password_reset_sent', 'welcome_sent', 'invite_created', 'invite_revoked', 'invite_emailed',
        'note_approved', 'note_rejected', 'note_hidden', 'note_unhidden',
        'tsk_proposal_accepted', 'tsk_proposal_rejected',
        'ai_key_set', 'ai_key_removed', 'ai_keys_rewrapped',
        'app_setting_changed',
        'lemma_form_added', 'lemma_form_updated', 'lemma_form_removed',
        'print_layout_created', 'print_layout_updated', 'print_layout_deleted',
        'print_layout_accepted', 'print_layout_rejected', 'print_layout_proposal_accepted', 'print_layout_proposal_rejected',
        'speaker_proposal_accepted', 'speaker_proposal_rejected'
    ));
