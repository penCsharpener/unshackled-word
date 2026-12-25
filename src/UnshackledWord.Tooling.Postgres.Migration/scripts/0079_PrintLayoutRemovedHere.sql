-- What was removed here and must not come back with a seed import (roadmap 0040.14, docs/seed-manifest.md).
--   PrintLayoutClearedPages     a recorded page that was cleared; the row goes when the page is recorded again
--   PrintLayoutDeletedEditions  an active edition that was deleted, by its seed key and ISBNs; no user, no name
--
-- Idempotent: safe to run again.

CREATE TABLE IF NOT EXISTS "unshackled-word"."PrintLayoutClearedPages"
(
    "PrintLayoutId" int4        NOT NULL,
    "Page"          int4        NOT NULL,
    "ClearedAt"     timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT "PrintLayoutClearedPages_PK" PRIMARY KEY ("PrintLayoutId", "Page"),
    CONSTRAINT "PrintLayoutClearedPages_PrintLayouts_FK" FOREIGN KEY ("PrintLayoutId") REFERENCES "unshackled-word"."PrintLayouts" ("Id") ON DELETE CASCADE,
    CONSTRAINT "PrintLayoutClearedPages_Page_CK" CHECK ("Page" >= 1)
);

CREATE TABLE IF NOT EXISTS "unshackled-word"."PrintLayoutDeletedEditions"
(
    "SeedKey"   uuid        NOT NULL,
    "Isbns"     text[]      NOT NULL,
    "DeletedAt" timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT "PrintLayoutDeletedEditions_PK" PRIMARY KEY ("SeedKey")
);

COMMENT ON TABLE "unshackled-word"."PrintLayoutClearedPages" IS 'Pages cleared here; a seed import leaves them empty.';
COMMENT ON TABLE "unshackled-word"."PrintLayoutDeletedEditions" IS 'Active editions deleted here; a seed import does not create them again.';
