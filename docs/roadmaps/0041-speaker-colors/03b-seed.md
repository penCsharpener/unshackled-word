# 0041 · Seed of the own layer (0041.9)

Files in `assets/seed/speakers/`, all CC0, UTF-8, LF, deterministic order:

| File | Content |
|---|---|
| `tags.csv` | `LxxRefId,Position,Occurrence,WordHash,Status,Speaker,Source`, one row per word; `Speaker` empty = narrator. Replaces the planned "ranges within a verse". |
| `run-items.csv` | `BibleBookId,Chapter,Kind,Speaker,Name,Confidence,Reason,State,FinalSpeaker,Words`; `Words` = `LxxRefId.Position.Occurrence.WordHash`, space separated |
| `app-speakers.csv` | `Key,NameDe,NameEn,ColorRank`: speakers created in the app whose key `speakers.csv` does not hold |

## What is exported, and why

- All confirmed and proposed tags, **narrator tags too**: without them a fresh installation would answer a corrected chapter differently.
- All run items except superseded ones. Pending items carry the proposed tags; **rejected and unknown items are needed so that a passage is not asked and paid for again**; accepted, changed and invalid items keep the review list equal. A superseded item has a newer answer.
- Not exported: user suggestions, model and run (`AgentRunId` NULL after import), users, names, emails, dates, and the words before and after with their hash, which hold downloaded values. The export reads only the own tables; nothing of `SpeakerSourceWords` (Clear Bible, Glyssen, MACULA alignment) reaches it.

## Import

Validated completely before the first write, one transaction, chapter locks, audit action `tags_imported` without a user. It needs the speaker list and source data (else skipped, `speakers-missing`).

- A word that no longer exists or whose hash differs is skipped and listed.
- Kept as here: a tag a person set or changed here (also a local `human` tag against a file `ai` tag), a removal a person made here, a decided item. Tags written by an import are replaced.
- A local pending item takes the file's decision (time of the import, no user). A new pending item is left out where its words already have a local pending answer, a person's answer or a decided tag. Proposed rows exist only with a pending item.
- Nothing else is deleted: only the proposed rows of an item that is decided by the import. A second import changes nothing.
- Words before and after and the hash of an item are computed again from the target database, own tags left out. So a passage with a later confirmed tag is stale again; one that was stale only because the source data changed is fresh after the import.
- App speakers keep their exported rank. A speaker of the files holding it gets the next free one (rule of 0083), an app speaker created here keeps it. Same key or same both names = already present.

## Migration 0086

`Speakers.AppCreated` (an import has no `CreatedByUserId`); a decided run item needs `DecidedAt` or a user, no longer a user; audit action `tags_imported`.

## Where

Setup step `speaker-tags-seed` after `speaker-source`; SeedDb verb `speaker-tags-seed export|import [--dry-run] [--dir DIR]`; `POST api/maintainer/speakers/seed/export` and `import`, `GET …/import/preview` (Admin, Maintainer); card in "Importe", export button also in "Wartung". The files ship with their header only until the first real tagging (0041.10).

Open edges: a rank appended to `speakers.csv` after an app speaker took it can differ between two installations; a word whose STEP text changed after an answer is exported with its current hash.
