-- Suggestions and review of printed editions (roadmap 0040.12).
--   PrintLayouts."RejectReason"  the maintainer's reason of a rejected edition, read by its author
--   PrintLayoutIsbns."Rejected"  an ISBN of a rejected edition stays on it but no longer blocks others
-- Accepting and rejecting write the admin log: extend "AdminLog_Action_CK" (last in 0076) by print_layout_proposal_accepted,
-- print_layout_proposal_rejected ("Details" = { proposalId, printLayoutId, page }), print_layout_accepted and print_layout_rejected
-- ("Details" = { printLayoutId, reason }).
--
-- Idempotent: safe to run again.

ALTER TABLE "unshackled-word"."PrintLayouts"
    ADD COLUMN IF NOT EXISTS "RejectReason" varchar(500) NULL;

ALTER TABLE "unshackled-word"."PrintLayouts" DROP CONSTRAINT IF EXISTS "PrintLayouts_RejectReason_CK";

ALTER TABLE "unshackled-word"."PrintLayouts"
    ADD CONSTRAINT "PrintLayouts_RejectReason_CK" CHECK ("RejectReason" IS NULL OR ("State" = 'rejected' AND char_length(btrim("RejectReason")) > 0));

ALTER TABLE "unshackled-word"."PrintLayoutIsbns"
    ADD COLUMN IF NOT EXISTS "Rejected" bool NOT NULL DEFAULT false;

UPDATE "unshackled-word"."PrintLayoutIsbns" i
SET "Rejected" = true
FROM "unshackled-word"."PrintLayouts" l
WHERE 1=1
    AND l."Id" = i."PrintLayoutId"
    AND l."State" = 'rejected'
    AND NOT i."Rejected";

ALTER TABLE "unshackled-word"."PrintLayoutIsbns" DROP CONSTRAINT IF EXISTS "PrintLayoutIsbns_PK";

ALTER TABLE "unshackled-word"."PrintLayoutIsbns"
    ADD CONSTRAINT "PrintLayoutIsbns_PK" PRIMARY KEY ("Isbn13", "PrintLayoutId");

-- an ISBN belongs to one edition that is not rejected
CREATE UNIQUE INDEX IF NOT EXISTS "PrintLayoutIsbns_Isbn13_UX" ON "unshackled-word"."PrintLayoutIsbns" ("Isbn13")
    WHERE NOT "Rejected";

COMMENT ON COLUMN "unshackled-word"."PrintLayouts"."RejectReason" IS 'Why a maintainer rejected the proposed edition; NULL if none was given.';
COMMENT ON COLUMN "unshackled-word"."PrintLayoutIsbns"."Rejected" IS 'True for an ISBN of a rejected edition; it does not block other editions.';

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
        'print_layout_accepted', 'print_layout_rejected', 'print_layout_proposal_accepted', 'print_layout_proposal_rejected'
    ));
