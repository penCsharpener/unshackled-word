# 0038 · API

Layout as for notes: `Application/Features/Reading` (`ReadingService`, `IReadingRepository`, validators), `Infrastructure/Reading/ReadingRepository`, contracts in `Domain.WebApi/Reading`, endpoints in `Tooling.WebApi/Endpoints/Reading`. Every endpoint has `[RequiresLogin]`, sends `Cache-Control: private, no-store` and filters by the signed-in user. A read-through of somebody else is a 404.

| Method and path | Purpose |
|---|---|
| `GET reading/passes` | Own read-throughs: id, name, active, started, finished, read and total verses |
| `POST reading/passes` | `{ name }` creates one and makes it active |
| `PATCH reading/passes/{id}` | `{ name?, active?, finished? }`; finishing also deactivates, activating a finished one reopens it; `active: false` is a 400 |
| `DELETE reading/passes/{id}` | Deletes it with all its ticks |
| `GET reading/chapter/{bookId}/{chapter}` | Active read-through and its read verses: `{ passId?, verses: [1,2,3] }`; optional `passId` query for another own one |
| `PUT reading/chapter/{bookId}/{chapter}` | `{ passId?, verses: [6,7], read: true }`, answer `{ passId, changed: [6,7] }` |
| `GET reading/passes/{id}/overview` | Per book and chapter: read and total, plus the chapter marked last and `firstVerse` where a chapter does not start at 1 (Psalm 143 is numbered 2 to 13) |

## Rules of the PUT

- `verses`: 1 to 200 distinct numbers. An unknown verse is a 400 and nothing is written.
- Without `passId` the active read-through is used, or "Durchgang 1" / "Read-through 1" is created if the user has none. Two parallel first ticks must end in one read-through (the unique index decides, the loser retries).
- With `passId` exactly that one is changed, even if another device has activated a different one meanwhile. A finished one answers 409.
