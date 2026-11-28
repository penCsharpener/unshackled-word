# 0032 · Goal

## What is wrong today

- There is one AI provider key for the whole server: `UNSHACKLEDWORD_AgentMapping__Profiles__ollama__ApiKey` in `.env` (`compose.yml` line 62, `deployment/.env.prod.example` line 37), bound into `AgentProfile.ApiKey` by `AgentProfiles.From`.
- Every Admin/Maintainer can start runs on that key: `AgentRunService`, `VocabFormRunService` and `VocabRootRunService` only check `profile.IsUsable` (key present), never whose key it is. The three executors (`AgentRunExecutor`, `VocabFormRunExecutor`, `VocabRootRunExecutor`) all use the same key, and the four adapters (`AnthropicAgentClient`, `GeminiAgentClient`, `OpenAiAgentClient`, `OllamaAgentClient`) read `Profile.ApiKey` directly.
- The key is a plain env var: visible in `docker inspect`, in the process environment, and to anyone with shell access to the host. Nothing ties spending to a person.
- The only configured profile (`ollama`, Ollama Cloud, `https://ollama.com`) knows one model (`gemma4:31b`). The run dialogs have no model dropdown: `AgentRunDialog` and `VocabAgentRunCard` offer a free-text "model" override with the default as placeholder, and `AgentProfileDto` does not carry the profile's `Models`.

## End state

- Each Admin/Maintainer stores their own key per profile under "Konto › KI-Schlüssel" (`/account/ai-keys`). The key is encrypted in Postgres (AES-GCM, master key outside the database), write-only in the UI (last 4 characters, created, last used, last rejection).
- A run uses the key of the user who started (or resumed) it, resolved inside the executor when the job runs. Without an own key, a profile that needs one is shown as unusable for that user, with a link to the key page.
- The `.env` key stays only as an Admin-only fallback (the "operator key"): an Admin without own key may run on it, a Maintainer never. Runs record which key paid (`KeySource` `own` | `operator`).
- Deactivating a user, or revoking their last write role, deletes their keys. Admins see who has a key for which profile, never the key.
- The `ollama` profile lists five more Ollama Cloud models, and both run dialogs pick the model from a dropdown fed by the profiles endpoint: curated models first, then the models of the caller's own account ([06-ollama-models.md](06-ollama-models.md)).

## Out of scope

- Per-user budgets or spend limits (caps stay per profile/model, see [02-decisions.md](02-decisions.md)).
- User-defined profiles or base URLs.
- Keys for non-write roles (`user`, `reviewer`, `ai`).
- A key vault service (HashiCorp Vault, cloud KMS); the master key comes from env or a Docker secret file.
- Changing the MCP `propose` token flow (roadmap 0016): MCP agents never call a model through the server.
