-- Word groups for colour rules (roadmap 0045.1, docs/roadmaps/0045-word-groups/02-design.md): a shared library that
-- only maintainers change.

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

COMMENT ON TABLE "unshackled-word"."ColorWordGroups" IS 'Word groups (roadmap 0045, CC0): shared by all colour layers, changed only by maintainers. CreatorUserId grants nothing.';
COMMENT ON TABLE "unshackled-word"."ColorWordGroupKeys" IS 'Strong''s keys of a word group.';
COMMENT ON TABLE "unshackled-word"."ColorBulkTagGroups" IS 'Word groups a rule names; a group in use cannot be deleted.';
