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

## Status (2026-11-28)

Plan only; nothing implemented. Revised after the maintainer interview (operator key as Admin-only fallback, resumer pays, curated + account models). Next step: 0032.1 (verify the Ollama tags with the maintainer's key).
