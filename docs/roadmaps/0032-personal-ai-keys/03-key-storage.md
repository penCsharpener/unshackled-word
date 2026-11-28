# 0032 · Key storage

## Master keys (configuration)

```jsonc
"AiKeys": {
  "ActiveKeyId": "k1",                  // id used for new and rewrapped rows
  "MasterKeys": { "k1": "<base64, 32 bytes>" },   // env: UNSHACKLEDWORD_AiKeys__MasterKeys__k1
  "MasterKeysFile": "/run/secrets/uw_ai_master_keys" // optional Docker secret, one "id=base64" per line
}
```

- Never in `appsettings*.json` (setup in [07-operations.md](07-operations.md)). Source: secrets JSON (`Program.local.cs`), env var, or the file. File and env are merged; the same id in both with different values is a startup error.
- `AiKeyOptions` (Application/Features/AiKeys) validates at startup: every value decodes to exactly 32 bytes, ids match `^[a-z0-9]{1,20}$`, `ActiveKeyId` exists. Invalid = the API does not start (wrong master key config is worse than none). Missing section = storage disabled (see [02-decisions.md](02-decisions.md)).
- Generation: `openssl rand -base64 32`.

## Cipher

`AiKeyCipher` (Application/Features/AiKeys, `System.Security.Cryptography.AesGcm`, no new package):

- `Encrypt(plain, AiKeyContext ctx)` → `(KeyId, Nonce[12], Ciphertext, Tag[16])` with a fresh `RandomNumberGenerator` nonce per call (every save, every rewrap).
- AAD = UTF-8 of `uw-ai-key:v1|{UserId}|{Profile}|{Kind}|{Host}` (`AiKeyContext`). A row copied to another user, profile or host fails to decrypt.
- `Decrypt` returns an `AiSecret`, never a `string`: `ToString()` → `"AiSecret(***)"`, no public property; the value is reachable only through `secret.Use(v => ...)` inside the adapters' `Authorize`. A Serilog destructuring policy (`AiSecretDestructuringPolicy`, registered in code next to the existing Serilog setup) renders it as `***` if it ever ends up in a log property.
- Unknown `KeyId` or tag mismatch → `AiKeyUnreadableException` with user id and profile only.

## Table (migration `0060_UserAiKeys.sql`)

Repo style (schema `unshackled-word`, quoted PascalCase, `_PK/_FK/_CK/_UQ`, idempotent, comments), not the lexio snake_case skill.

```sql
CREATE TABLE IF NOT EXISTS "unshackled-word"."UserAiKeys"
(
    "Id"            int4          GENERATED ALWAYS AS IDENTITY,
    "UserId"        int4          NOT NULL,
    "Profile"       varchar(50)   NOT NULL,   -- AgentMapping:Profiles:<name>, lower-case
    "Kind"          varchar(20)   NOT NULL,   -- kind at save time, part of the AAD
    "Host"          varchar(253)  NOT NULL,   -- base URL host at save time, part of the AAD
    "MasterKeyId"   varchar(20)   NOT NULL,
    "Nonce"         bytea         NOT NULL,
    "Ciphertext"    bytea         NOT NULL,
    "Tag"           bytea         NOT NULL,
    "Last4"         varchar(4)    NOT NULL,
    "CreatedAt"     timestamptz   NOT NULL DEFAULT now(),
    "UpdatedAt"     timestamptz   NOT NULL DEFAULT now(),
    "LastUsedAt"    timestamptz   NULL,
    "LastFailedAt"  timestamptz   NULL,
    "LastFailure"   varchar(20)   NULL,       -- code only: rejected | unreadable | host_changed
    CONSTRAINT "UserAiKeys_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "UserAiKeys_User_FK" FOREIGN KEY ("UserId") REFERENCES "unshackled-word"."Users" ("Id") ON DELETE CASCADE,
    CONSTRAINT "UserAiKeys_Nonce_CK" CHECK (octet_length("Nonce") = 12),
    CONSTRAINT "UserAiKeys_Tag_CK" CHECK (octet_length("Tag") = 16),
    CONSTRAINT "UserAiKeys_LastFailure_CK" CHECK ("LastFailure" IS NULL OR "LastFailure" IN ('rejected', 'unreadable', 'host_changed'))
);
CREATE UNIQUE INDEX IF NOT EXISTS "UserAiKeys_UserProfile_UQ" ON "unshackled-word"."UserAiKeys" ("UserId", "Profile");
CREATE INDEX IF NOT EXISTS "UserAiKeys_MasterKey_idx" ON "unshackled-word"."UserAiKeys" ("MasterKeyId");

ALTER TABLE "unshackled-word"."AgentRuns" ADD COLUMN IF NOT EXISTS "KeyUserId" int4 NULL;  -- + FK AgentRuns_KeyUser_FK in a DO block
```

Same script: `AdminLog_Action_CK` gets `ai_key_set`, `ai_key_removed`, `ai_keys_rewrapped` (copy the full list from 0046 and append). Comments: table "never part of the seed, never exported"; `Last4` "last four characters, shown to the owner"; `KeyUserId` "user whose key the run uses; set on start and resume; NULL = before 0032 or a keyless local profile". `HealthChecks.ExpectedMigration` → 60.

`Last4` is only written for keys of at least 16 characters (validator); shorter input is refused, so the last 4 never are most of the key.

## Repository (Infrastructure/AiKeys)

`AiKeyRepository` (Dapper, raw string SQL): `ListForUserAsync` (metadata only, never `Nonce/Ciphertext/Tag`), `GetSealedAsync(userId, profile)` (the only query that selects ciphertext, internal to `AiKeyResolver`), `UpsertAsync` (+ admin log in one transaction), `DeleteAsync`, `DeleteForUserAsync(userId, transaction)` (used by deactivation and role revoke), `MarkUsedAsync`, `MarkFailedAsync(code)`, `CountByMasterKeyAsync`, `RewrapAllAsync`.

## Redaction

`SecretRedactor.Redact(text, AiSecret)` replaces the key, its URL-encoded form and any `Bearer \S+` / `x-api-key: \S+` / `x-goog-api-key: \S+` with `***`. `AgentHttpAdapter` runs every `Snippet(text)` and exception message through it before building an `AgentModelException`, so `StatusNote`, `VocabRootRunItems` and logs only see redacted text.

## Rotation

1. Add `k2` to `MasterKeys`, set `ActiveKeyId=k2`, restart. New saves use `k2`; old rows still decrypt with `k1`.
2. Admin: "Neu verschlüsseln" (`POST api/admin/ai-keys/rewrap`) decrypts and re-encrypts every row with the active key in one transaction per batch of 100; admin log `ai_keys_rewrapped` with counts only.
3. When `GET api/admin/ai-keys/status` shows 0 rows on `k1`, remove `k1` from config.

A compromised master key: rotate as above, then ask every user to replace their key at the provider (a rewrap does not help if ciphertexts and the old master key both leaked).
