# Design

## DDL (`0091_ColorWordGroups.sql`, idempotent)

```sql
CREATE TABLE IF NOT EXISTS "unshackled-word"."ColorWordGroups"
(
    "Id"            int4         GENERATED ALWAYS AS IDENTITY,
    "SeedKey"       uuid         NOT NULL DEFAULT uuidv7(),
    "CreatorUserId" int4         NULL,
    "Name"          varchar(60)  NOT NULL,
    "Description"   varchar(500) NULL,
    CONSTRAINT "ColorWordGroups_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "ColorWordGroups_SeedKey_UQ" UNIQUE ("SeedKey"),
    CONSTRAINT "ColorWordGroups_Users_FK" FOREIGN KEY ("CreatorUserId") REFERENCES "unshackled-word"."Users" ("Id")
);

CREATE TABLE IF NOT EXISTS "unshackled-word"."ColorWordGroupKeys"
(
    "GroupId"    int4        NOT NULL,
    "StrongsKey" varchar(10) NOT NULL,
    CONSTRAINT "ColorWordGroupKeys_PK" PRIMARY KEY ("GroupId", "StrongsKey"),
    CONSTRAINT "ColorWordGroupKeys_ColorWordGroups_FK" FOREIGN KEY ("GroupId") REFERENCES "unshackled-word"."ColorWordGroups" ("Id") ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS "unshackled-word"."ColorBulkTagGroups"
(
    "BulkTagId" int4 NOT NULL,
    "GroupId"   int4 NOT NULL,
    CONSTRAINT "ColorBulkTagGroups_PK" PRIMARY KEY ("BulkTagId", "GroupId"),
    CONSTRAINT "ColorBulkTagGroups_ColorBulkTags_FK" FOREIGN KEY ("BulkTagId") REFERENCES "unshackled-word"."ColorBulkTags" ("Id") ON DELETE CASCADE,
    CONSTRAINT "ColorBulkTagGroups_ColorWordGroups_FK" FOREIGN KEY ("GroupId") REFERENCES "unshackled-word"."ColorWordGroups" ("Id")
);

CREATE INDEX IF NOT EXISTS "ColorBulkTagGroups_GroupId_idx" ON "unshackled-word"."ColorBulkTagGroups" ("GroupId");
```

Check against 0088 how creator ids and seed keys behave on import and user deactivation, and keep the same rules.

## Matching

A rule's keys are its own keys plus the keys of its groups, minus its excluded keys. Group keys count as keys (a key wins
over a word class), in `ColorRuleMatcher` and in `ColorRuleSql`.

## API

- `GET api/colorGroups` and `GET api/colorGroups/{id}` (public; list with number of keys and of rules; one group also with its keys and the layers that use it, without hidden ones).
- `POST`, `PUT {id}`, `DELETE {id}` (`Admin`/`Maintainer`; 409 while a rule uses the group).
- Rule create, update and preview take `groupIds`; rule answers return them.
- Changes of a group drop the cached chapter answers and previews of every layer that uses it.
- `CreatorUserId` only says who made a group; it grants nothing. Seeded groups have none.

## Seed

`color-layers/groups.csv`; rules name their groups by seed key. Import order: groups before rules.

## Screens

- Main menu "Wortgruppen", page `/color-groups` (list) and `/color-groups/:id` (name, description, keys, layers whose rules use it).
- Keys are filled with the existing Strong's search and `ColorRuleChapterBox`; lemmas shown, number as hover tip.
- Rule editor: a choice "Wortgruppe hinzufügen" below the word classes, chosen groups as removable chips.
- One new shared component: `StrongsKeyChips` (search plus chips; `StrongsKeyList` was taken), moved out of `ColorRuleForm`. Page parts are page-local.
- "Als Gruppe speichern" on a rule's keys, for maintainers.
- Without the role the pages are read-only.
