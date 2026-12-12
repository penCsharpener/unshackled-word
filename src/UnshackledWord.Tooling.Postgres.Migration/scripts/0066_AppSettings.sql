-- Runtime settings an Admin changes in the app (gear menu "Einstellungen"):
--   AppSettings          key/value table; a missing row means "use the configuration" (appsettings)
--   AgentMaxTokensPerRun first key: token cap of new agent runs, replaces AgentMapping:Profiles:<name>:MaxTokensPerRun when set
-- Changing a setting writes the admin log: extend "AdminLog_Action_CK" (migrations 0035, 0043, 0046, 0060) by app_setting_changed.
--
-- Idempotent: safe to run again.

CREATE TABLE IF NOT EXISTS "unshackled-word"."AppSettings"
(
    "Key"             varchar(100) NOT NULL,
    "Value"           text         NOT NULL,
    "UpdatedAt"       timestamptz  NOT NULL DEFAULT now(),
    "UpdatedByUserId" int4         NOT NULL,
    CONSTRAINT "AppSettings_PK" PRIMARY KEY ("Key"),
    CONSTRAINT "AppSettings_UpdatedByUser_FK" FOREIGN KEY ("UpdatedByUserId") REFERENCES "unshackled-word"."Users" ("Id")
);

COMMENT ON TABLE "unshackled-word"."AppSettings" IS 'Runtime settings changed by an Admin in the app; a missing row means the configuration value applies. Every change is in AdminLog (app_setting_changed).';
COMMENT ON COLUMN "unshackled-word"."AppSettings"."Key" IS 'Setting name, e.g. AgentMaxTokensPerRun (token cap of new agent runs, replaces the profile cap MaxTokensPerRun).';
COMMENT ON COLUMN "unshackled-word"."AppSettings"."Value" IS 'Invariant text of the value (numbers without separators); parsed by the application.';

ALTER TABLE "unshackled-word"."AdminLog" DROP CONSTRAINT IF EXISTS "AdminLog_Action_CK";

ALTER TABLE "unshackled-word"."AdminLog"
    ADD CONSTRAINT "AdminLog_Action_CK" CHECK ("Action" IN (
        'user_created', 'user_updated', 'role_granted', 'role_revoked', 'user_deactivated', 'user_reactivated',
        'password_reset_sent', 'welcome_sent', 'invite_created', 'invite_revoked', 'invite_emailed',
        'note_approved', 'note_rejected', 'note_hidden', 'note_unhidden',
        'tsk_proposal_accepted', 'tsk_proposal_rejected',
        'ai_key_set', 'ai_key_removed', 'ai_keys_rewrapped',
        'app_setting_changed'
    ));
