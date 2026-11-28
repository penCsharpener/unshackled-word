# Roadmap 0032: Personal AI keys

Folder roadmap (see the `roadmap-folder` skill): open only the file you need.

| File | Content |
|---|---|
| [01-goal.md](01-goal.md) | The shared `.env` key today, end state, out of scope |
| [02-decisions.md](02-decisions.md) | Maintainer decisions, plan decisions (per profile, host binding, resume, CLI, MCP), code findings |
| [03-key-storage.md](03-key-storage.md) | Master keys, AES-GCM cipher and AAD, `UserAiKeys` (migration 0060), repository, redaction, rotation |
| [04-run-key-resolution.md](04-run-key-resolution.md) | How start, resume and the background executors resolve the key; failure cases |
| [05-api-and-ui.md](05-api-and-ui.md) | Own-key and admin endpoints, profiles DTO, key page, run dialogs, admin pages |
| [06-ollama-models.md](06-ollama-models.md) | Five more Ollama Cloud models, tag verification, model dropdown (first slice) |
| [07-operations.md](07-operations.md) | compose / `.env` / `docs/deployment.md` changes, README, Bruno, CLAUDE.md suggestions |
| [08-tasks.md](08-tasks.md) | Task table (backend and frontend woven) |
| [09-risks.md](09-risks.md) | Risks worth naming before starting |

## Status (2026-11-29)
Rows 0032.1 and 0032.1f done (0.17.0): models in both appsettings, `AgentProfileDto.models`, model `Select` in `AgentRunDialog` and `VocabAgentRunCard`; the tags `deepseek-v4.1-flash`, `glm-5.3-flash`, `kimi-k3.1-pro`, `mistral-large-4`, `deepseek-v4-pro` are unverified (only to be checked against `/api/tags` with 0032.7).
Row 0032.2 backend done (0.17.1): `AiKeyOptions` (env, secrets JSON, `MasterKeysFile`, startup validation; a single configured key is active without `ActiveKeyId`), `AiKeyCipher`, `AiSecret` + `AiSecretDestructuringPolicy` (WebApi and AgentWorker), `SecretRedactor`, migration `0060_UserAiKeys.sql`, `AiKeyRepository.ListForUserAsync`, `GET api/auth/ai-keys`. The admin log actions `ai_key_set`, `ai_key_removed`, `ai_keys_rewrapped` exist in the backend; the frontend (`lib/admin/log.ts`, i18n) follows with 0032.2f. Next step: 0032.2f (key page, read-only).
Row 0032.3 backend done (0.17.2): `PUT` / `DELETE api/auth/ai-keys/{profile}` (`Endpoints/Auth/AiKeys/Set|Remove`), `AiKeyService.SetAsync` / `RemoveAsync`, `AiKeyRepository.UpsertAsync` / `DeleteAsync` (upsert and admin log `ai_key_set` / `ai_key_removed` in one transaction, details `profile` and `replaced` only), Bruno `SetAiKey` / `RemoveAiKey` with an uncommitted `aiKey` variable. The API has no request-body logging (no Serilog request logging, no HttpLogging), so no route exclusion was needed. Next step: 0032.3f (frontend actions, admin log labels).
Rows 0032.2f and 0032.3f done (0.17.3): `components/AiKeyManager` (rows per profile with kind · host, `StatusBadge`, `…last4`, angelegt / zuletzt genutzt; Hinterlegen / Ersetzen via password field, never pre-filled and cleared after every save attempt; Entfernen with confirm `Dialog`; `EmptyState` when storage is disabled), `pages/AiKeysPage` at `/account/ai-keys` (role notice for plain users), `UserMenu` entry "KI-Schlüssel" after Passkeys for Admin/Maintainer, `aiKeysApi` in `lib/auth/api.ts`, i18n `account.aiKeys.*`, admin log labels for `ai_key_set`, `ai_key_removed`, `ai_keys_rewrapped`. "Testen" follows with the test endpoint. Next step: 0032.4.
Rows 0032.4 and 0032.4f done (0.17.4): deactivation and revoking the last of Admin/Maintainer delete the keys inside the existing transactions (`AiKeyRepository.DeleteForUserAsync`, static, takes the transaction); `user_deactivated` details gain `aiKeysDeleted` (only when above 0), role revoke writes one `ai_key_removed` per profile with reason `role_revoked`; `UserDetail.aiKeyProfiles` (names only); `AdminUserDetailPage` shows "KI-Schlüssel: …", the deactivate dialog and the roles section warn "Löscht n KI-Schlüssel" (the roles section has no dialog, so the warning is an inline note). Next step: 0032.5.
