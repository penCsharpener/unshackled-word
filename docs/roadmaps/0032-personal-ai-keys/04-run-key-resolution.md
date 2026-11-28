# 0032 · Key resolution in runs

## Shape

```
start / resume / estimate (request, user U)          background job (AgentRunManager → executor)
  IAiKeyResolver.StatusAsync(U, profile)               run.KeyUserId = U
    ok → AgentRuns.KeyUserId = U, status queued          IAiKeyResolver.ResolveAsync(U, profile) → AiCredential
    missing/unreadable → 400 with reason                 IAgentModelClientFactory.Create(profile, credential)
                                                          before each package: credential.StillValidAsync()
```

- The request never decrypts. It checks that a readable row exists (`StatusAsync`: `ok | missing | unreadable | host_changed | storage_disabled | not_required`) and stores `KeyUserId`. The job decrypts when it runs, so nothing secret lives in the queue, in `AgentRuns`, or in the request scope.
- `AiCredential` (Application/Features/AiKeys) holds the `AiSecret`, the row id and `UpdatedAt`; it lives in the executor's scope and is dropped when the run ends. Keyless local profiles get `AiCredential.None`.
- `AgentProfile` loses `ApiKey`, `HasApiKey` and the env-var text of `UnusableReason`. `IsUsable` becomes "config valid"; whether a user can run it is `IAiKeyResolver.StatusAsync`. `AgentProfiles.From` logs a warning per profile that still has an `ApiKey` setting (name only) and ignores it.
- `AgentModelClientFactory.Create(profile, credential)`; the four adapters take the credential in their constructor and call `credential.Secret.Use(...)` in `Authorize`. Anthropic `x-api-key`, Gemini `x-goog-api-key`, OpenAI/Ollama `Authorization: Bearer` (only when the credential is not `None`).

## Where it plugs in

| Place | Today | After |
|---|---|---|
| `AgentRunService` start / resume / estimate | `profile.IsUsable` | `StatusAsync(caller, profile)`; set `KeyUserId` on start and resume; estimate adds a warning instead of failing |
| `VocabFormRunService`, `VocabRootRunService` | same | same as above |
| `AgentRunExecutor`, `VocabFormRunExecutor`, `VocabRootRunExecutor` | `_profiles.Find(...).IsUsable` | `ResolveAsync(run.KeyUserId, profile)`; failure → run `failed` with the note below |
| `Profiles` endpoint | `Usable = p.IsUsable` | per caller: `usable`, `keyRequired`, `keyStatus`, `unusableReason` (see [05-api-and-ui.md](05-api-and-ui.md)) |
| `AgentRunManager.StartAsync` | warns about keyless profiles | warns only about leftover `ApiKey` settings and a missing master key |
| `Tooling.AgentWorker` | key from config | stored key of `--user`, or `AGENTWORKER_API_KEY` (see [02-decisions.md](02-decisions.md)) |

## Failure cases (run status notes, German UI text from the code, English here)

| Case | When noticed | Run | Key row |
|---|---|---|---|
| No key / key removed before the job starts | `ResolveAsync` | `failed`: "No API key of user {name} for profile {p}. Store one under Konto › KI-Schlüssel and resume." | — |
| Key removed mid-run | `StillValidAsync` before the next package (one indexed select on `Id`, `UpdatedAt`) | `failed` (resumable), the package in flight finishes | — |
| Key replaced mid-run | same check sees a newer `UpdatedAt` | re-resolves and continues with the new key | — |
| Provider 401/403 | `AgentModelErrorKind.Auth` | `failed`: "Provider rejected the API key of {name} for profile {p} (HTTP 401)." No retry; `AgentRunExecutor` learns to stop on `Auth` like the vocab executors | `LastFailure = rejected`, `LastFailedAt` |
| Master key missing / unknown key id / tag mismatch | `ResolveAsync` | `failed`: "Stored key cannot be read (master key changed). Enter it again." | `LastFailure = unreadable` |
| Profile host changed in config | AAD check | `failed`: "Profile {p} now points to another host; enter the key again." | `LastFailure = host_changed` |
| API restart mid-run | existing `MarkInterruptedRunsAsync` | `failed` (resumable), unchanged | — |
| User deactivated or last write role revoked mid-run | keys deleted in that transaction | stops at the next package like "key removed" | deleted |

A successful package sets `LastUsedAt` (at most once per minute per row) and clears `LastFailure`. Notes name the user by display name, never the key or its last 4.

## Who resumes

Resume sets `KeyUserId` to the caller, so another maintainer can finish a run on their own key; the status note says "Resumed by {name} (own key)." The run list shows the key owner next to the creator when they differ.
