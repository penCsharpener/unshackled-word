# 0032 · API and UI

## Own keys (`Endpoints/Auth/AiKeys/<Action>/Endpoint.cs`, route group `auth`, roles Admin/Maintainer)

| Endpoint | Request | Response |
|---|---|---|
| `GET api/auth/ai-keys` | — | `{ storageEnabled, items: [{ profile, kind, host, keyRequired, hasKey, last4?, createdAt?, updatedAt?, lastUsedAt?, lastFailure?, lastFailedAt? }] }`, one item per configured profile |
| `PUT api/auth/ai-keys/{profile}` | `{ apiKey }` | the item (no key). 400 unknown profile / profile needs no key / length < 16 or > 512 / whitespace inside; 409 storage disabled |
| `DELETE api/auth/ai-keys/{profile}` | — | 204; 404 when none |
| `POST api/auth/ai-keys/{profile}/test` | — | `{ ok, status (ok/rejected/unreachable), models: [tag], missingConfiguredTags: [tag] }`; calls the provider's model list once with the stored key (Ollama `GET /api/tags`, OpenAI-compatible `GET /models`, Anthropic `GET /v1/models`, Gemini `GET /v1beta/models`); rate-limited per user (strict policy) |

- FluentValidation per request; the `apiKey` property is the only place a key enters the API. Request logging must not capture bodies of these routes (check Serilog request logging; add the route to the body-exclusion if body logging exists).
- `PUT` and `DELETE` write `ai_key_set` / `ai_key_removed` to `AdminLog` (actor = target = caller, details `{ "profile": "ollama", "replaced": true }`).
- Code: `Application/Features/AiKeys` (`AiKeyCipher`, `AiKeyOptions`, `AiSecret`, `AiCredential`, `IAiKeyResolver`, `AiKeyService`, `SecretRedactor`), `Infrastructure/AiKeys` (`AiKeyRepository`, `AiKeyResolver`, `AiKeyProbe` for the test call), `EndpointServices.cs` in the slice.

## Admin (`Endpoints/Admin/AiKeys`, Admin only)

| Endpoint | Response |
|---|---|
| `GET api/admin/ai-keys/status` | `{ storageEnabled, activeKeyId, rowsByMasterKey: { k1: 3 }, users: [{ userId, displayName, profiles: ["ollama"] }] }` — no `last4`, no dates beyond `updatedAt` |
| `POST api/admin/ai-keys/rewrap` | `{ rewrapped, failed }`; admin log `ai_keys_rewrapped` with the counts |

`AdminUserDetail` gets `aiKeyProfiles: string[]`; deactivation details get `aiKeysDeleted`.

## Profiles endpoint (`GET api/maintainer/agent-runs/profiles`)

`AgentProfileDto` gains `models: [{ tag, inputPricePerMillion, outputPricePerMillion, maxTokensPerRun? }]` (0032.1), then `keyRequired`, `keyStatus` (`ok | missing | unreadable | host_changed | storage_disabled | not_required`) and a per-caller `usable` / `unusableReason` (0032.5). Never a key, never `last4`.

## Frontend (`src/UnshackledWord.Web`)

- **Model dropdown (0032.1f):** `AgentRunDialog` "Erweitert" and `VocabAgentRunCard` replace the free-text model field with a `Select` of `profile.models` (default model first, marked "Standard"). Price 0 shows "im Abo". Free text goes away: unknown tags have no prices or caps.
- **Key page `/account/ai-keys` (0032.2f, 0032.3f):** `pages/AiKeysPage.tsx`, linked from `UserMenu` next to "Passkeys", visible for Admin/Maintainer (`RequireRole`). Proposed new component **`AiKeyManager`** (propose in chat before building, register in `Components.md`): one row per profile with kind and host, `StatusBadge` (kein Schlüssel / hinterlegt / abgelehnt / unlesbar / nicht nötig), `…{last4}`, created/last used; actions "Hinterlegen" / "Ersetzen" (password-type `TextField`, `autocomplete="off"`, cleared after save, never pre-filled), "Entfernen" (confirm `Dialog`), "Testen" (shows the account's models and the configured tags it lacks). Storage disabled → `EmptyState` with the admin hint. Same shape as `PasskeyManager`; if the reviewer prefers, a `variant` of a generic credential list instead.
- **Run dialogs (0032.5f):** an unusable profile shows its reason; `missing` adds a link "Schlüssel hinterlegen" to `/account/ai-keys`. Run list (`AgentRunsSection`, `VocabAgentRunCard`) shows "Schlüssel: {name}" when the key owner is not the creator.
- **Admin (0032.4f, 0032.9f):** `AdminUserDetailPage` lists the profiles the user holds keys for; the deactivate dialog says "löscht n KI-Schlüssel". `AdminUsersPage` gets a section "KI-Schlüssel" with storage state, rows per master key id and the "Neu verschlüsseln" button.
- i18n: `account.aiKeys.*`, `admin.aiKeys.*`, `agent.dialog.model*` in `de.ts` and `en.ts` (generic masculine in German: "Nutzer", no participles). Admin log page renders the three new actions.
- Design tokens only; `bun run check` in the container.
