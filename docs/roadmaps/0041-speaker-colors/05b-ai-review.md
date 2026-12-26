# 0041 · AI run: storage, review, endpoints

Belongs to [05a](05a-ai-run.md). The storage of answers is 0041.8b, the review 0041.8c; the migration comes with 0041.8a.

## Two places for a proposal

- **`SpeakerWordTags`, `Status = 'proposed'`**: one row per word (`Source = 'ai'`, `AgentRunId`, `UpdatedByUserId` = the AI user of the run). The seed (0041.9) exports these rows, and the public endpoints read only `confirmed` ones.
- **`SpeakerRunItems`**: one row per answered speech with reason, confidence, words before and after, and the decision. `unknown` and `invalid` exist only here, because there is no tag for them.

Reason: the primary key of `SpeakerWordTags` allows one proposal per word and has no place for a reason, and an `unknown` must be remembered so that the next run does not pay for it again. A pending item and its rows live and die together: accept, reject and supersede always treat all words of the item.

## Tables (`0085_SpeakerTagRuns.sql`)

Checked against Postgres 18 with the schema of 0084, twice in a row. `ExpectedMigration` becomes 85.

```sql
CREATE TABLE IF NOT EXISTS "unshackled-word"."SpeakerTagRuns"
(
    "AgentRunId"  int4        NOT NULL,
    "Selection"   varchar(11) NOT NULL,
    "BibleBookId" int4        NULL,              -- NULL = whole Bible
    CONSTRAINT "SpeakerTagRuns_PK" PRIMARY KEY ("AgentRunId"),
    CONSTRAINT "SpeakerTagRuns_Run_FK" FOREIGN KEY ("AgentRunId") REFERENCES "unshackled-word"."AgentRuns" ("Id") ON DELETE CASCADE,
    CONSTRAINT "SpeakerTagRuns_Selection_CK" CHECK ("Selection" IN ('gaps', 'uncertain', 'range', 'calibration'))
);

-- the plan of a run, written at the start: progress, resume, calibration result
CREATE TABLE IF NOT EXISTS "unshackled-word"."SpeakerRunPassages"
(
    "Id"          int4         GENERATED ALWAYS AS IDENTITY,
    "AgentRunId"  int4         NOT NULL,
    "Ordinal"     int4         NOT NULL,
    "BibleBookId" int4         NOT NULL,
    "Chapter"     int4         NOT NULL,         -- Elberfelder counting, as all verses here
    "FromVerse"   int4         NOT NULL,
    "ToVerse"     int4         NOT NULL,
    "State"       varchar(8)   NOT NULL DEFAULT 'planned',
    "Problem"     varchar(300) NULL,             -- why a passage failed
    "Result"      jsonb        NULL,             -- counts; for a calibration also the differences
    CONSTRAINT "SpeakerRunPassages_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "SpeakerRunPassages_UQ" UNIQUE ("AgentRunId", "Ordinal"),
    CONSTRAINT "SpeakerRunPassages_Run_FK" FOREIGN KEY ("AgentRunId") REFERENCES "unshackled-word"."AgentRuns" ("Id") ON DELETE CASCADE,
    CONSTRAINT "SpeakerRunPassages_State_CK" CHECK ("State" IN ('planned', 'answered', 'failed')),
    CONSTRAINT "SpeakerRunPassages_Verses_CK" CHECK ("FromVerse" <= "ToVerse")
);

CREATE TABLE IF NOT EXISTS "unshackled-word"."SpeakerRunItems"
(
    "Id"              int4         GENERATED ALWAYS AS IDENTITY,
    "AgentRunId"      int4         NULL,         -- NULL = imported from the seed (0041.9)
    "BibleBookId"     int4         NOT NULL,
    "Chapter"         int4         NOT NULL,
    "FirstVerse"      int4         NOT NULL,
    "Kind"            varchar(8)   NOT NULL,     -- speaker | narrator | unknown | invalid
    "SpeakerId"       int4         NULL,         -- what the AI proposed
    "Name"            varchar(80)  NULL,         -- unknown: who it is, when not in the list
    "Confidence"      varchar(4)   NULL,
    "Reason"          varchar(200) NULL,         -- of the AI; invalid: what the validator refused
    "Words"           jsonb        NOT NULL,     -- SpeakerProposalWord[], as in SpeakerTagProposals
    "BaseHash"        char(64)     NOT NULL,     -- SpeakerProposalRules.BaseHash over these words
    "State"           varchar(10)  NULL,         -- NULL for unknown and invalid
    "FinalSpeakerId"  int4         NULL,         -- state changed: the maintainer's speaker, NULL = narrator
    "DecidedByUserId" int4         NULL,
    "DecidedAt"       timestamptz  NULL,
    "CreatedAt"       timestamptz  NOT NULL DEFAULT now(),
    CONSTRAINT "SpeakerRunItems_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "SpeakerRunItems_Run_FK" FOREIGN KEY ("AgentRunId") REFERENCES "unshackled-word"."AgentRuns" ("Id") ON DELETE SET NULL,
    CONSTRAINT "SpeakerRunItems_Speakers_FK" FOREIGN KEY ("SpeakerId") REFERENCES "unshackled-word"."Speakers" ("Id"),
    CONSTRAINT "SpeakerRunItems_FinalSpeakers_FK" FOREIGN KEY ("FinalSpeakerId") REFERENCES "unshackled-word"."Speakers" ("Id"),
    CONSTRAINT "SpeakerRunItems_DecidedBy_FK" FOREIGN KEY ("DecidedByUserId") REFERENCES "unshackled-word"."Users" ("Id"),
    CONSTRAINT "SpeakerRunItems_Kind_CK" CHECK ("Kind" IN ('speaker', 'narrator', 'unknown', 'invalid')),
    CONSTRAINT "SpeakerRunItems_Speaker_CK" CHECK (("Kind" = 'speaker') = ("SpeakerId" IS NOT NULL)),
    CONSTRAINT "SpeakerRunItems_Confidence_CK" CHECK ("Confidence" IN ('high', 'low')),
    CONSTRAINT "SpeakerRunItems_State_CK" CHECK (("Kind" IN ('speaker', 'narrator')) = ("State" IS NOT NULL)
        AND "State" IN ('pending', 'accepted', 'changed', 'rejected', 'superseded')),
    CONSTRAINT "SpeakerRunItems_Decided_CK" CHECK (("State" IN ('accepted', 'changed', 'rejected')) = ("DecidedByUserId" IS NOT NULL))
);

CREATE INDEX IF NOT EXISTS "SpeakerRunItems_Review_idx" ON "unshackled-word"."SpeakerRunItems" ("State", "BibleBookId", "Chapter", "FirstVerse", "Id");
CREATE INDEX IF NOT EXISTS "SpeakerRunItems_Run_idx" ON "unshackled-word"."SpeakerRunItems" ("AgentRunId");

ALTER TABLE "unshackled-word"."SpeakerWordTags" DROP CONSTRAINT IF EXISTS "SpeakerWordTags_Run_FK";
ALTER TABLE "unshackled-word"."SpeakerWordTags"
    ADD CONSTRAINT "SpeakerWordTags_Run_FK" FOREIGN KEY ("AgentRunId") REFERENCES "unshackled-word"."AgentRuns" ("Id") ON DELETE SET NULL;

ALTER TABLE "unshackled-word"."SpeakerTagAudit" DROP CONSTRAINT IF EXISTS "SpeakerTagAudit_Action_CK";
ALTER TABLE "unshackled-word"."SpeakerTagAudit"
    ADD CONSTRAINT "SpeakerTagAudit_Action_CK" CHECK ("Action" IN ('tags_set', 'tags_reset', 'speaker_created', 'proposal_accepted', 'ai_accepted'));

ALTER TABLE "unshackled-word"."AgentRuns" DROP CONSTRAINT IF EXISTS "AgentRuns_Mode_CK";
ALTER TABLE "unshackled-word"."AgentRuns"
    ADD CONSTRAINT "AgentRuns_Mode_CK" CHECK ("Mode" IN ('fill-open', 'redo', 'lemma', 'vocab-form', 'lxx-tag', 'vocab-root', 'composition', 'strongs-german', 'form-gloss', 'form-fill', 'speaker-tag'));
```

Also the `COMMENT ON` lines: the three tables, and in `AgentRuns` the comments of `Mode`, `BibleBookId`, `FromHebRefId`, `ToHebRefId` and `IncludeConfirmed` as last written in 0073, extended by `speaker-tag`.

## Storing an answer

Per task, one transaction with `SpeakerTagRepository.LockChapterAsync`:

1. Read the values of the chapter again (`ReadValuesAsync`). Words that got a confirmed tag during the call, or whose text or source value changed, are left out of their item. **What a person confirms during the run wins.** An item without words is not stored and counted as `overtaken`.
2. `SpeakerTagRules.Set(words, speakerId)` decides as for a direct write. If nothing would change (`range`: the source says the same and names no alternative), no item is stored; the words count as `same`. `uncertain` always yields an item, because naming one of the alternatives settles the question.
3. Pending items that share a word become `superseded` and their proposed rows are deleted. Without `askAgain` this happens only if another run stored something meanwhile.
4. Insert the item (`pending`; `unknown` and `invalid` without state) and one proposed row per word of its changes.
5. Set the passage to `answered` with the counts (`words`, `proposed`, `unknown`, `invalid`, `same`, `overtaken`).

Built in 0041.8b: `words` and `same` count words; `proposed`, `unknown`, `invalid` and `overtaken` count items. Only a `speaker` or `narrator` item supersedes. A word whose text or source value changed during the call is left out like a confirmed one. `estimatedCostUsd` is omitted for a model without price. Contracts: `Domain.WebApi/Speakers/SpeakerRunContracts.cs`.

Proposals are not written to `SpeakerTagAudit`: they change nothing visible, and the item is their record.

## Decisions

All under the chapter lock, one transaction per item, lock before row lock as in `SpeakerProposalRepository.AcceptAsync`.

| | Accept | Change | Reject |
|---|---|---|---|
| Stale (`BaseHash` over the words of the item differs) | refused | refused | allowed |
| Writes | `SpeakerTagRules.Set` for the words of the item, through `SpeakerTagRepository.ApplyAsync` | the same with the chosen speaker or narrator | — |
| `Source` of the confirmed tags | `ai`, with `AgentRunId` | `human`, without run | — |
| Audit | `ai_accepted` | `ai_accepted` | none, the item records it |
| State | `accepted` | `changed`, `FinalSpeakerId` | `rejected` |
| Proposed rows of the item | deleted | deleted | deleted |

- Needed in 0041.6 code: `SpeakerTagRules.Set` gets an optional `source` (default `human`), and `SpeakerTagWrite` an optional `AgentRunId`, which the upsert stores instead of `NULL`.
- If the source meanwhile says the same, `Set` stores nothing; the item is accepted all the same.
- A maintainer who sets a tag directly in the reader makes the items over these words stale. The list shows this; only rejecting is left. There is no forced accept, as in 0041.7.
- No reason is asked for a rejection: the author is a model.
- Suggestions of users (`SpeakerTagProposals`) are independent. Accepting one side makes the other stale if they share a word.
- Changing the **range** is done in the reader: the row links to the editor (`?speakers=`).

## Endpoints

Group `api/maintainer/speakers/ai`, `[RequiresLogin]`, `Roles(Admin, Maintainer)`, `no-store`, contracts in `Domain.WebApi/Speakers/SpeakerRunContracts.cs`. Nulls are omitted. Cancel, resume, status and list are the existing `api/maintainer/agent-runs/…`.

| Endpoint | Request | Response |
|---|---|---|
| `POST runs/estimate` | `selection`, `bibleBookId?`, for `range` `fromChapter`, `fromVerse`, `toChapter`, `toVerse`; `limit?`, `askAgain`, `profile`, `model?` | `profile`, `model`, `promptVersion`, `passages`, `verses`, `words`, `requests`, `estimatedInputTokens`, `estimatedCachedInputTokens`, `estimatedOutputTokens`, `estimatedCostUsd`, `maxTokens?`, `maxCostUsd?`, `exceedsCap`, `calibration?`, `calibrationNeeded`, `warnings[]`; 404 when nothing is left |
| `POST runs` | the same, `maxTokens?`, `maxCostUsd?`, `withoutCalibration` | 202 `AgentRunDto`; 409 while a `speaker-tag` run is active; 400 when `calibrationNeeded` and not `withoutCalibration` |
| `GET runs/{runId}/report` | — | `runId`, `selection`, `bibleBookId?`, `passages`, `answered`, `failed`, `words`, `proposed`, `unknown`, `invalid`, `same`, `overtaken`, `review` (`pending`, `accepted`, `changed`, `rejected`, `superseded`), `calibration?`, `items[]` (only `unknown`, `invalid` and failed passages, at most 500), `speakers[]` |
| `GET proposals` | `state` (`pending` default, `decided`, `unknown`), `bibleBookId?`, `runId?`, `confidence?`, `page`, `pageSize` (20, max 50) | `proposals[]`, `speakers[]`, `total`, `pending`, `page`, `pageSize` |
| `GET proposals/{id}/preview` | `level` | `SpeakerProposalPreviewResponse`, pending only |
| `POST proposals/decide` | `ids` (1 to 50, distinct), `action` (`accept`, `change`, `reject`), for `change` either `speakerId` or `narrator: true` and exactly one id | 200 `results[]`: `id`, `status` (`ok`, `stale`, `notPending`, `notFound`), `pending` |

- A row of `proposals[]`: `id`, `runId?`, `model?`, `bibleBookId`, `chapter`, `kind`, `speakerId?`, `name?`, `suggestedSpeakerId?` (the speaker whose name equals `name`), `confidence?`, `reason?`, `state?`, `finalSpeakerId?`, `stale`, `words[]` (`SpeakerProposalWordResponse`), `createdAt`, `decidedAt?`, `decidedByDisplayName?`. Order: book, chapter, verse, id; decided ones newest first.
- `state=unknown` lists `unknown` and `invalid` items of whose words none has a confirmed tag yet; `state=decided` lists accepted, changed and rejected ones.
- `calibration` (also in the estimate): `runId`, `model`, `promptVersion`, `finishedAt`, `verses`, `words`, `matching`, `wrong`, `unknown`, `border`, `speeches`, `speechesRight`, `agreement`, `unknownShare`, `passed`; in the report also `differences[]` ([05c](05c-ai-calibration.md)).
- `decide` treats the ids one after the other, each in its own transaction: one stale row does not stop the others. The answer names each result; its `pending` (beside `results[]`, not per id) counts all pending items afterwards. `change` with an unknown `speakerId` is a 400. Built in 0041.8c.
- Validators: `selection` is one of the four values, book 1 to 66, `range` in one book, `limit` 1 to 2,000, caps positive.
- Bruno: one request per endpoint in `api/unshackled-word/Speakers`.

## Tests (0041.8c, storage in 0041.8b)

- Database: storing twice supersedes and leaves one proposed row per word; a word confirmed during the call keeps the person's tag; accept writes `ai` with run id, change `human`; reject deletes the rows; stale is refused and leaves both tables as they were; a batch with one stale id decides the others; accepting where the source agrees stores no tag.
- The chapter answer, "Offen" and the tag version ignore proposed rows. A STEP re-import keeps items and rows.
- Endpoints: 401 without login, 403 for a user, validators, 409 for a second run, 400 without calibration.
- Migration: runs twice; `MigrationsHealthCheck` expects 85.
