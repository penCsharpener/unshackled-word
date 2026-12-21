# 0038 · Data model

One new migration with the next free number (0074 on `main` today). It only adds tables.

```sql
CREATE TABLE IF NOT EXISTS "unshackled-word"."ReadingPasses"
(
    "Id"         int4 GENERATED ALWAYS AS IDENTITY NOT NULL,
    "UserId"     int4                              NOT NULL,
    "Name"       varchar(80)                       NOT NULL,
    "IsActive"   bool        DEFAULT false         NOT NULL,
    "StartedAt"  timestamptz DEFAULT now()         NOT NULL,
    "FinishedAt" timestamptz                       NULL,
    CONSTRAINT "ReadingPasses_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "ReadingPasses_Users_FK" FOREIGN KEY ("UserId") REFERENCES "unshackled-word"."Users" ("Id"),
    CONSTRAINT "ReadingPasses_Active_CK" CHECK (NOT ("IsActive" AND "FinishedAt" IS NOT NULL))
);

CREATE INDEX IF NOT EXISTS "ReadingPasses_User_idx"
    ON "unshackled-word"."ReadingPasses" ("UserId");

CREATE UNIQUE INDEX IF NOT EXISTS "ReadingPasses_OneActive_uq"
    ON "unshackled-word"."ReadingPasses" ("UserId") WHERE "IsActive";

CREATE TABLE IF NOT EXISTS "unshackled-word"."ReadingPassVerses"
(
    "PassId"   int4                      NOT NULL,
    "HebRefId" int4                      NOT NULL,
    "ReadAt"   timestamptz DEFAULT now() NOT NULL,
    CONSTRAINT "ReadingPassVerses_PK" PRIMARY KEY ("PassId", "HebRefId"),
    CONSTRAINT "ReadingPassVerses_Pass_FK" FOREIGN KEY ("PassId")
        REFERENCES "unshackled-word"."ReadingPasses" ("Id") ON DELETE CASCADE
);
```

`HebRefId` is the verse id used everywhere (John 3:1 = `43003001`), so a chapter is one range on the primary key. A complete read-through has 31,169 rows.

## Rules

- **Read = a row exists.** Marking inserts with `ON CONFLICT DO NOTHING`, so the first `ReadAt` stays. Unmarking deletes the row.
- **Marking is idempotent** and returns the verses that really changed. Undo sends exactly those back with the opposite value. Undoing an unmark sets a new `ReadAt`.
- **"Bis hier" is decided in the client:** the unread run that ends at the verse. Earlier gaps stay gaps. The API only ever receives verse lists.
- **No foreign key to `Elb1871Verses`,** because an import may rebuild that table and must not delete progress. The API checks on write that the verses exist.
- **Totals count `Elb1871Verses`,** never the structure endpoint (see [02-decisions.md](02-decisions.md)).

## Why not store ranges or one bitmap per chapter

Both save space nobody needs at this scale. Ranges need split and merge logic for every tick, a bitmap loses `ReadAt`, and two devices marking at once would overwrite each other.
