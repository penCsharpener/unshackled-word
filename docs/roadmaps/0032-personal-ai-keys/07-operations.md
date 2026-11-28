# 0032 · Operations, docs and CLAUDE.md

## Config files

| File | Change |
|---|---|
| `compose.yml` (API service, line 62) | keep `UNSHACKLEDWORD_AgentMapping__Profiles__ollama__ApiKey`, comment it as "operator key: Admin-only fallback, empty = off"; add `UNSHACKLEDWORD_AiKeys__ActiveKeyId=${AI_KEYS_ACTIVE_KEY_ID:-}` and `UNSHACKLEDWORD_AiKeys__MasterKeys__k1=${AI_KEYS_MASTER_KEY_K1:-}` with a comment "empty = personal AI keys disabled" |
| `deployment/.env.prod.example` | the "AI agent runs" block keeps the profile key, commented "optional, Admin-only fallback", and gets `AI_KEYS_ACTIVE_KEY_ID=k1`, `AI_KEYS_MASTER_KEY_K1=<openssl rand -base64 32>` |
| `deployment/compose.prod.yml` | optional: a `secrets:` entry `uw_ai_master_keys` mounted at `/run/secrets/uw_ai_master_keys` plus `UNSHACKLEDWORD_AiKeys__MasterKeysFile` |
| `appsettings.json` (WebApi, AgentWorker) | no `ApiKey`, no `AiKeys:MasterKeys`; `AiKeys:ActiveKeyId` may stay empty |
| `.env` of existing installs | nothing to change: the old key becomes the operator key (Admins only after 0032.5); delete the line to turn the fallback off |

## `docs/deployment.md`

- §4.2 `.env` example: add the two `AI_KEYS_*` lines; mark the profile key as the optional Admin-only operator key.
- New subsection "Personal AI keys" after "Session keys": what it is (each maintainer stores their own provider key under Konto › KI-Schlüssel, encrypted with the master key), generate with `openssl rand -base64 32`, optional Docker secret file format (`k1=<base64>` per line), rotation steps from [03-key-storage.md](03-key-storage.md) (add `k2`, set active, restart, "Neu verschlüsseln", remove `k1` at 0 rows).
- "Backups": keep the master key in the password manager **next to but separate from** the database dump. Losing it makes every stored AI key unreadable; nothing else breaks, users enter their keys again (the key page shows "unlesbar"). A dump plus the master key together is as good as the plain keys, so they must not sit in the same backup location.
- "LXX (roadmap 0028)": "need a model profile and your own key on the key page".
- Upgrade note for 0.17: Admins keep running on the `.env` key; Maintainers enter their own key at `/account/ai-keys` before their next run.

## README / Bruno

- README roadmap list: add 0032.
- Bruno: `api/unshackled-word/Auth/AiKeys/{List,Put,Delete,Test}.bru`; the `Put` request uses an environment variable `aiKey` that is not committed (`.env` of the Bruno collection, git-ignored).

## CLAUDE.md suggestions (task 0032.12, do not edit CLAUDE.md before the maintainer agrees)

Proposed text for the "Direction and decisions" list:

> **Personal AI keys (roadmap 0032):** the profile `ApiKey` from env is only an Admin-only fallback (operator key, `AgentRuns.KeySource`); Maintainers always run on their own key. Each Admin/Maintainer stores their own key per profile (`UserAiKeys`, AES-GCM, master key `AiKeys:MasterKeys` from env or Docker secret, AAD = user + profile + kind + host). Keys are write-only: no API returns them, nothing logs them; `AiSecret` is the only carrier and is decrypted only inside the run executors and the key test call. Runs use the key of `AgentRuns.KeyUserId` (starter or last resumer). Deactivation or losing the last write role deletes the keys. Profiles in `appsettings.json` never hold an `ApiKey` value (env only). Account models only for profiles with `AllowAccountModels`. Never accept a user-supplied base URL. `Tooling.AgentWorker` uses the stored key of `--user` or `AGENTWORKER_API_KEY` (CLI only).

And for "Architecture": a line listing `Application/Features/AiKeys`, `Infrastructure/AiKeys`, `Endpoints/Auth/AiKeys`, `Endpoints/Admin/AiKeys`, migration 0060, `pages/AiKeysPage`, `components/AiKeyManager`, and the leak test `AiKeyLeakTests`.
