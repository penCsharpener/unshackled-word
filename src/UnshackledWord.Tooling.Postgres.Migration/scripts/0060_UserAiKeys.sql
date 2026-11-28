-- Personal AI keys (roadmap 0032.2): every Admin/Maintainer stores their own provider key per agent profile
-- (AgentMapping:Profiles:<name>). The key is encrypted with AES-GCM under a master key from env or a Docker secret
-- (AiKeys:MasterKeys, never in the database); "MasterKeyId" names that master key, so rotation can rewrap row by row.
-- The AAD binds a row to user, profile, kind and host: a row copied to another user or a profile pointed at another host
-- no longer decrypts. Never part of the seed, never exported.
--
-- Runs remember whose key pays: "AgentRuns"."KeyUserId" (starter or last resumer) and "KeySource" (own key or the
-- Admin-only operator key from the profile's ApiKey setting).
--
-- Saving and removing a key write the admin log: extend "AdminLog_Action_CK" (migrations 0035, 0043, 0046) by ai_key_set,
-- ai_key_removed and ai_keys_rewrapped (details never contain the key, only profile names and counts).
--
-- Idempotent: safe to run again.

CREATE TABLE IF NOT EXISTS "unshackled-word"."UserAiKeys"
(
    "Id"              int4           GENERATED ALWAYS AS IDENTITY,
    "UserId"          int4           NOT NULL,
    "Profile"         varchar(50)    NOT NULL,
    "Kind"            varchar(20)    NOT NULL,
    "Host"            varchar(253)   NOT NULL,
    "MasterKeyId"     varchar(20)    NOT NULL,
    "Nonce"           bytea          NOT NULL,
    "Ciphertext"      bytea          NOT NULL,
    "Tag"             bytea          NOT NULL,
    "Last4"           varchar(4)     NOT NULL,
    "AccountModels"   jsonb          NULL,
    "ModelsCheckedAt" timestamptz    NULL,
    "CreatedAt"       timestamptz    NOT NULL DEFAULT now(),
    "UpdatedAt"       timestamptz    NOT NULL DEFAULT now(),
    "LastUsedAt"      timestamptz    NULL,
    "LastFailedAt"    timestamptz    NULL,
    "LastFailure"     varchar(20)    NULL,
    CONSTRAINT "UserAiKeys_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "UserAiKeys_User_FK" FOREIGN KEY ("UserId") REFERENCES "unshackled-word"."Users" ("Id") ON DELETE CASCADE,
    CONSTRAINT "UserAiKeys_Nonce_CK" CHECK (octet_length("Nonce") = 12),
    CONSTRAINT "UserAiKeys_Tag_CK" CHECK (octet_length("Tag") = 16),
    CONSTRAINT "UserAiKeys_AccountModels_CK" CHECK ("AccountModels" IS NULL OR jsonb_typeof("AccountModels") = 'array'),
    CONSTRAINT "UserAiKeys_LastFailure_CK" CHECK ("LastFailure" IS NULL OR "LastFailure" IN ('rejected', 'unreadable', 'host_changed'))
);

CREATE UNIQUE INDEX IF NOT EXISTS "UserAiKeys_UserProfile_UQ" ON "unshackled-word"."UserAiKeys" ("UserId", "Profile");

CREATE INDEX IF NOT EXISTS "UserAiKeys_MasterKey_idx" ON "unshackled-word"."UserAiKeys" ("MasterKeyId");

COMMENT ON TABLE "unshackled-word"."UserAiKeys" IS 'Personal AI provider keys per user and agent profile (roadmap 0032), AES-GCM encrypted under a master key from env. Never part of the seed, never exported.';
COMMENT ON COLUMN "unshackled-word"."UserAiKeys"."Profile" IS 'Agent profile name (AgentMapping:Profiles:<name>), lower-case; part of the AAD.';
COMMENT ON COLUMN "unshackled-word"."UserAiKeys"."Kind" IS 'Provider kind of the profile at save time (anthropic | gemini | openai | ollama); part of the AAD.';
COMMENT ON COLUMN "unshackled-word"."UserAiKeys"."Host" IS 'Host of the profile base URL at save time; part of the AAD, so a profile pointed at another host cannot decrypt the key.';
COMMENT ON COLUMN "unshackled-word"."UserAiKeys"."MasterKeyId" IS 'Id of the master key (AiKeys:MasterKeys) the row is encrypted with; rotation rewraps rows to the active id.';
COMMENT ON COLUMN "unshackled-word"."UserAiKeys"."Nonce" IS 'AES-GCM nonce (12 bytes), fresh for every save and rewrap.';
COMMENT ON COLUMN "unshackled-word"."UserAiKeys"."Ciphertext" IS 'AES-GCM ciphertext of the key; only read by the key resolver inside run executors and the key test.';
COMMENT ON COLUMN "unshackled-word"."UserAiKeys"."Tag" IS 'AES-GCM authentication tag (16 bytes).';
COMMENT ON COLUMN "unshackled-word"."UserAiKeys"."Last4" IS 'Last four characters, shown to the owner (keys have at least 16 characters).';
COMMENT ON COLUMN "unshackled-word"."UserAiKeys"."AccountModels" IS 'JSON array of model tags the account offers (from the last key test, max 500); NULL = never tested.';
COMMENT ON COLUMN "unshackled-word"."UserAiKeys"."ModelsCheckedAt" IS 'When "AccountModels" was last read from the provider.';
COMMENT ON COLUMN "unshackled-word"."UserAiKeys"."LastFailure" IS 'Code only: rejected | unreadable | host_changed; cleared by a successful package.';

ALTER TABLE "unshackled-word"."AgentRuns"
    ADD COLUMN IF NOT EXISTS "KeyUserId" int4 NULL;

ALTER TABLE "unshackled-word"."AgentRuns"
    ADD COLUMN IF NOT EXISTS "KeySource" varchar(10) NULL;

DO
$$
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'AgentRuns_KeyUser_FK') THEN
            ALTER TABLE "unshackled-word"."AgentRuns"
                ADD CONSTRAINT "AgentRuns_KeyUser_FK" FOREIGN KEY ("KeyUserId") REFERENCES "unshackled-word"."Users" ("Id");
        END IF;
    END
$$;

ALTER TABLE "unshackled-word"."AgentRuns"
    DROP CONSTRAINT IF EXISTS "AgentRuns_KeySource_CK";

ALTER TABLE "unshackled-word"."AgentRuns"
    ADD CONSTRAINT "AgentRuns_KeySource_CK" CHECK ("KeySource" IS NULL OR "KeySource" IN ('own', 'operator'));

CREATE INDEX IF NOT EXISTS "AgentRuns_KeyUser_idx" ON "unshackled-word"."AgentRuns" ("KeyUserId") WHERE "KeyUserId" IS NOT NULL;

COMMENT ON COLUMN "unshackled-word"."AgentRuns"."KeyUserId" IS 'User whose key the run uses; set on start and resume; NULL = before 0032 or a keyless local profile.';
COMMENT ON COLUMN "unshackled-word"."AgentRuns"."KeySource" IS 'own = the key of "KeyUserId" from UserAiKeys; operator = the profile ApiKey from env (Admins only); NULL = before 0032 or keyless.';

ALTER TABLE "unshackled-word"."AdminLog" DROP CONSTRAINT IF EXISTS "AdminLog_Action_CK";

ALTER TABLE "unshackled-word"."AdminLog"
    ADD CONSTRAINT "AdminLog_Action_CK" CHECK ("Action" IN (
        'user_created', 'user_updated', 'role_granted', 'role_revoked', 'user_deactivated', 'user_reactivated',
        'password_reset_sent', 'welcome_sent', 'invite_created', 'invite_revoked', 'invite_emailed',
        'note_approved', 'note_rejected', 'note_hidden', 'note_unhidden',
        'tsk_proposal_accepted', 'tsk_proposal_rejected',
        'ai_key_set', 'ai_key_removed', 'ai_keys_rewrapped'
    ));
