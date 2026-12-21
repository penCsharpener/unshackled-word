-- Reading progress per verse (roadmap 0038, docs/roadmaps/0038-reading-progress/03-data-model.md).
-- A read verse is a row in ReadingPassVerses. HebRefId has no foreign key on purpose: an import may rebuild Elb1871Verses and must not delete progress.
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

COMMENT ON TABLE "unshackled-word"."ReadingPasses" IS 'Named read-throughs of a user (roadmap 0038); at most one is active. Personal data: only the owner may read it, never logged or exported.';
COMMENT ON COLUMN "unshackled-word"."ReadingPassVerses"."HebRefId" IS 'Read verse as BBCCCVVV; checked against Elb1871Verses on write.';
