-- Septuagint equivalent per Hebrew morpheme (roadmap 0043.3, docs/roadmaps/0043-lxx-equivalents/03-matching-and-model.md).
--   MaculaHebrewTokens."LxxSource…"  the MACULA columns greek and greekstrong as delivered; only for matching, never returned by the API.
--   MaculaHebrewTokens."Lxx…"        derived by LxxEquivalentService from the Swete text. "LxxWordId" set = exactly this word, only "LxxForm" set = the
--                                    word is certain, its position is not, both NULL = nothing certain.
--   MaculaImports."ColumnsVersion"   which columns the last import read, so that SeedDb fills new ones although the pinned commit is unchanged.
-- The columns stay empty until the setup step "macula" runs once more. CC BY 4.0 (Biblica), downloaded, never part of the repo seed.
--
-- Idempotent: safe to run again.

ALTER TABLE "unshackled-word"."MaculaHebrewTokens"
    ADD COLUMN IF NOT EXISTS "LxxSourceForm"    varchar(100) NULL
  , ADD COLUMN IF NOT EXISTS "LxxSourceStrongs" varchar(20)  NULL
  , ADD COLUMN IF NOT EXISTS "LxxForm"          varchar(100) NULL
  , ADD COLUMN IF NOT EXISTS "LxxStrongs"       varchar(20)  NULL
  , ADD COLUMN IF NOT EXISTS "LxxWordId"        int4         NULL
        CONSTRAINT "MaculaHebrewTokens_LxxWord_FK" REFERENCES "unshackled-word"."LxxWords" ("Id") ON DELETE SET NULL;

CREATE INDEX IF NOT EXISTS "MaculaHebrewTokens_LxxWord_idx" ON "unshackled-word"."MaculaHebrewTokens" ("LxxWordId") WHERE "LxxWordId" IS NOT NULL;
CREATE INDEX IF NOT EXISTS "MaculaHebrewTokens_LxxStrongs_idx" ON "unshackled-word"."MaculaHebrewTokens" ("LxxStrongs") WHERE "LxxStrongs" IS NOT NULL;

ALTER TABLE "unshackled-word"."MaculaImports"
    ADD COLUMN IF NOT EXISTS "ColumnsVersion" int2 NOT NULL DEFAULT 1;

COMMENT ON COLUMN "unshackled-word"."MaculaHebrewTokens"."LxxSourceForm" IS 'MACULA column greek as delivered (χ written as ξ, some cells hold only signs); only for matching, never returned by the API. NULL = empty cell.';
COMMENT ON COLUMN "unshackled-word"."MaculaHebrewTokens"."LxxSourceStrongs" IS 'MACULA column greekstrong as delivered (old numbers of inflected forms); only for matching. NULL = empty cell.';
COMMENT ON COLUMN "unshackled-word"."MaculaHebrewTokens"."LxxForm" IS 'Derived (0043.3): the equivalent in Swete''s spelling without punctuation; NULL = nothing certain.';
COMMENT ON COLUMN "unshackled-word"."MaculaHebrewTokens"."LxxStrongs" IS 'Derived (0043.3): Strong''s number of LxxForm in STEP form (G0746), inflected forms mapped to the lemma; NULL = unknown.';
COMMENT ON COLUMN "unshackled-word"."MaculaHebrewTokens"."LxxWordId" IS 'Derived (0043.3): the Swete word; set only when form and position are both certain.';
COMMENT ON COLUMN "unshackled-word"."MaculaImports"."ColumnsVersion" IS 'Version of the TSV columns the last import read (MaculaColumns in code); a lower one than the code''s makes SeedDb fill the new columns without a new commit.';
