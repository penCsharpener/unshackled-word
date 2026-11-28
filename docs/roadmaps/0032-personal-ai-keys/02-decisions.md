# 0032 · Decisions

## Given by the maintainer (2026-11-28)

- **No shared key, no fallback.** The `.env` key is removed entirely; profile config keeps only kind, base URL, model, models map, schema mode and caps.
- **Storage:** encrypted in Postgres with AES-GCM, master key from env or Docker secret, a key id per row for rotation, a fresh nonce per row, AAD binding user and provider. Write-only in the UI (last 4 characters, created, last used). Decrypted only inside the run executor (and the key test call, see below); never logged, never returned by an API, never in audit rows, telemetry or run reports; redacted in exceptions and Serilog.
- **Lifecycle:** keys are deleted when the user is deactivated; an admin cannot read keys; the admin log records set and remove, never the value.
- **One mechanism for all four provider kinds** (Anthropic, Gemini, OpenAI-compatible, Ollama).
- **Caps stay per profile/model** (`MaxTokensPerRun`, `MaxCostPerRun`, `MaxVersesPerPackage`); no per-user budgets.
- **Background jobs** resolve the key of the user who started the run, when the job runs; removed or rejected keys end the run with a clear note.
- **Conventions:** new numbered SQL script, Dapper only, vertical slice endpoints, frontend per `Components.md`, de/en i18n, no new dependency without asking.
- **First slice:** more Ollama Cloud models plus a model dropdown, independent of the key work.

## Decided in this plan (2026-11-28)

- **Key per user per profile, not per kind.** A profile is a provider account (roadmap 0016, [07-providers-and-caching.md](../0016-agent-mapping/07-providers-and-caching.md)). Kind `openai` covers OpenAI, OpenRouter, vLLM and LM Studio, so a per-kind key would be sent to whichever `openai` profile runs next. Today there is one profile per kind, so for users the two are the same.
- **Bound to the profile's host.** The row stores the base URL host at save time and the AAD contains it. If an admin points the profile at a different host, the stored key no longer decrypts for it and the user must enter it again. A config change cannot quietly send keys to a new server.
- **No user-supplied base URL** (no SSRF surface). Profiles come only from `appsettings.json`; the API takes a profile name and nothing else.
- **Who may store keys:** Admin and Maintainer, the roles that can start runs. Revoking the last of the two roles deletes the keys too (admin log `ai_key_removed`, reason `role_revoked`).
- **Resume uses the resumer's key.** `AgentRuns.KeyUserId` is set on start and on every resume to the user who triggered it; `CreatedByUserId` stays the creator. Old runs (from before this roadmap) have `KeyUserId` NULL and get one on their next resume. No data migration: nobody can say whose key the `.env` key was, so the maintainer enters it again on the key page.
- **Local profiles stay keyless.** `RequiresApiKey` (local host, not Anthropic/Gemini) keeps working; such a profile runs with no credential.
- **Master key optional, like object storage.** Without `AiKeys:MasterKeys`, the API starts normally, the key page says storage is not configured, saving is refused, and every profile that needs a key is unusable.
- **Key test call.** `POST api/auth/ai-keys/{profile}/test` decrypts the caller's key and calls the provider's model list once (no tokens spent). It also answers which configured model tags the account can actually use ([06-ollama-models.md](06-ollama-models.md)).
- **CLI (`Tooling.AgentWorker`):** resolves the stored key of `--user` through the same resolver (needs the master key in its secrets JSON). For local experiments only, it also accepts the env var `AGENTWORKER_API_KEY`, read by its `Program` and handed to the run in memory, never bound through configuration, so the WebApi cannot pick it up. Neither present: the CLI stops with a message naming both options.
- **MCP:** unchanged. `Tooling.McpServer` never calls a model (MCP agents pay their own tokens), so it needs no AI key; the `propose` token (roadmap 0016) stays the only credential there.
- **Leftover `ApiKey` in config is ignored with a warning** (profile name only, never the value) instead of stopping the API, so an old `.env` does not break a deploy; [07-operations.md](07-operations.md) says to delete it.
- **Why not ASP.NET Data Protection:** it is already in the box, but its key ring lives in the optional `dataprotection` volume, unencrypted at rest on Linux, and losing it is documented as harmless (sessions only). Tying AI keys to it would change that promise. Own AES-GCM with an explicit master key keeps the rule simple: lose the master key, re-enter the keys.

## Findings the plan rests on

- `AgentHttpAdapter` already maps HTTP 401/403 to `AgentModelErrorKind.Auth`; the vocab executors stop on it, `AgentRunExecutor` does not yet.
- `GeminiAgentClient` sends the key in the `x-goog-api-key` header, not in the URL, so OTel `AddHttpClientInstrumentation` (`TelemetryExtensions`) never records it. Adapters use a static `HttpClient`, so there is no `IHttpClientFactory` header logging either.
- Error texts carry `Snippet(text)` of the provider response into `AgentRuns.StatusNote`; a provider that echoes the key would put it there. Hence the redactor in [03-key-storage.md](03-key-storage.md).
- `ApiTokens` (migration 0029) is the pattern for per-user secrets (hash + prefix, `LastUsedAt`, FK to `Users`); `AdminLog_Action_CK` was last widened in `0046_TskCurationProposals.sql`.
- `UserAdminRepository.DeactivateAsync` and the role-revoke path already run in one transaction with the admin log append.
