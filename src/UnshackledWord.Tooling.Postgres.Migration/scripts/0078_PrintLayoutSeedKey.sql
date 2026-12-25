-- Seed of printed editions (roadmap 0040.14, docs/seed-manifest.md).
--   PrintLayouts."SeedKey"           identity of an edition across installations; "Id" differs from database to database
--   PrintLayouts."SettingsByUserId"  who set the settings and ISBNs here last; NULL = they came from the seed file, which may then replace them
--
-- Idempotent: safe to run again.

ALTER TABLE "unshackled-word"."PrintLayouts"
    ADD COLUMN IF NOT EXISTS "SeedKey" uuid NOT NULL DEFAULT gen_random_uuid();

CREATE UNIQUE INDEX IF NOT EXISTS "PrintLayouts_SeedKey_UX" ON "unshackled-word"."PrintLayouts" ("SeedKey");

-- editions that exist when the column is added were all made here: the backfill runs only then
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1
                   FROM information_schema.columns c
                   WHERE c.table_schema = 'unshackled-word'
                       AND c.table_name = 'PrintLayouts'
                       AND c.column_name = 'SettingsByUserId') THEN
        ALTER TABLE "unshackled-word"."PrintLayouts"
            ADD COLUMN "SettingsByUserId" int4 NULL,
            ADD CONSTRAINT "PrintLayouts_SettingsBy_FK" FOREIGN KEY ("SettingsByUserId") REFERENCES "unshackled-word"."Users" ("Id");

        UPDATE "unshackled-word"."PrintLayouts" l
        SET "SettingsByUserId" = l."CreatedByUserId";
    END IF;
END
$$;

COMMENT ON COLUMN "unshackled-word"."PrintLayouts"."SeedKey" IS 'Identity of the edition in assets/seed/print-layouts.';
COMMENT ON COLUMN "unshackled-word"."PrintLayouts"."SettingsByUserId" IS 'Last local writer of settings and ISBNs; NULL after a seed import.';
