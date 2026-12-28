-- Colour coding of the biblical text (roadmap 0044.3, docs/roadmaps/0044-color-coding/04-model.md).
--   ColorLayers             a public CC0 colour code of one user; only the creator edits it
--   ColorStyles             meaning and look (the legend); a mark is a colour name, never a value
--   ColorSpans              reader tags, with ColorSpanWords (source words) and ColorSpanGerman (corrections in the Elb1871)
--   ColorBulkTags           rules, with ColorBulkTagKeys (Strong's keys) and ColorBulkTagExceptions (single occurrences left out)
--
-- STEP words are addressed by (LxxRefId, Position, Occurrence) as in "SpeakerWordTags", not by STEP row id, so a STEP re-import keeps the tags.
-- No colour code is shipped: all tables stay empty.
--
-- Idempotent: safe to run again.

CREATE TABLE IF NOT EXISTS "unshackled-word"."ColorLayers"
(
    "Id"             int4         GENERATED ALWAYS AS IDENTITY,
    "SeedKey"        uuid         NOT NULL,
    "Name"           varchar(80)  NOT NULL,
    "Description"    varchar(500) NULL,
    "CreatorUserId"  int4         NULL,
    "Cc0ConfirmedAt" timestamptz  NOT NULL,
    "InSeed"         bool         NOT NULL DEFAULT false,
    "HiddenAt"       timestamptz  NULL,
    "HiddenReason"   varchar(300) NULL,
    "CreatedAt"      timestamptz  NOT NULL DEFAULT now(),
    "UpdatedAt"      timestamptz  NOT NULL DEFAULT now(),
    CONSTRAINT "ColorLayers_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "ColorLayers_SeedKey_UQ" UNIQUE ("SeedKey"),
    CONSTRAINT "ColorLayers_Users_FK" FOREIGN KEY ("CreatorUserId") REFERENCES "unshackled-word"."Users" ("Id")
);

CREATE TABLE IF NOT EXISTS "unshackled-word"."ColorStyles"
(
    "Id"                int4        GENERATED ALWAYS AS IDENTITY,
    "LayerId"           int4        NOT NULL,
    "Name"              varchar(60) NOT NULL,
    "SortOrder"         int2        NOT NULL,
    "Background"        varchar(8)  NULL,
    "Brackets"          varchar(8)  NULL,
    "Quotes"            varchar(8)  NULL,
    "QuotesDouble"      bool        NOT NULL DEFAULT false,
    "Underline"         varchar(8)  NULL,
    "DottedUnderline"   varchar(8)  NULL,
    "Box"               varchar(8)  NULL,
    "Circle"            varchar(8)  NULL,
    "MarginLine"        varchar(8)  NULL,
    "Bold"              bool        NOT NULL DEFAULT false,
    "Italic"            bool        NOT NULL DEFAULT false,
    CONSTRAINT "ColorStyles_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "ColorStyles_ColorLayers_FK" FOREIGN KEY ("LayerId") REFERENCES "unshackled-word"."ColorLayers" ("Id") ON DELETE CASCADE,
    CONSTRAINT "ColorStyles_AnyMark_CK" CHECK (
        num_nonnulls("Background", "Brackets", "Quotes", "Underline", "DottedUnderline", "Box", "Circle", "MarginLine") > 0 OR "Bold" OR "Italic"),
    CONSTRAINT "ColorStyles_Background_CK" CHECK ("Background" IN ('yellow', 'orange', 'red', 'pink', 'purple', 'blue', 'teal', 'green', 'brown', 'grey')),
    CONSTRAINT "ColorStyles_Brackets_CK" CHECK ("Brackets" IN ('yellow', 'orange', 'red', 'pink', 'purple', 'blue', 'teal', 'green', 'brown', 'grey')),
    CONSTRAINT "ColorStyles_Quotes_CK" CHECK ("Quotes" IN ('yellow', 'orange', 'red', 'pink', 'purple', 'blue', 'teal', 'green', 'brown', 'grey')),
    CONSTRAINT "ColorStyles_Underline_CK" CHECK ("Underline" IN ('yellow', 'orange', 'red', 'pink', 'purple', 'blue', 'teal', 'green', 'brown', 'grey')),
    CONSTRAINT "ColorStyles_DottedUnderline_CK" CHECK ("DottedUnderline" IN ('yellow', 'orange', 'red', 'pink', 'purple', 'blue', 'teal', 'green', 'brown', 'grey')),
    CONSTRAINT "ColorStyles_Box_CK" CHECK ("Box" IN ('yellow', 'orange', 'red', 'pink', 'purple', 'blue', 'teal', 'green', 'brown', 'grey')),
    CONSTRAINT "ColorStyles_Circle_CK" CHECK ("Circle" IN ('yellow', 'orange', 'red', 'pink', 'purple', 'blue', 'teal', 'green', 'brown', 'grey')),
    CONSTRAINT "ColorStyles_MarginLine_CK" CHECK ("MarginLine" IN ('yellow', 'orange', 'red', 'pink', 'purple', 'blue', 'teal', 'green', 'brown', 'grey'))
);

CREATE TABLE IF NOT EXISTS "unshackled-word"."ColorSpans"
(
    "Id"          int4        GENERATED ALWAYS AS IDENTITY,
    "LayerId"     int4        NOT NULL,
    "StyleId"     int4        NOT NULL,
    "BibleBookId" int4        NOT NULL,
    "Chapter"     int4        NOT NULL,
    "CreatedAt"   timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT "ColorSpans_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "ColorSpans_ColorLayers_FK" FOREIGN KEY ("LayerId") REFERENCES "unshackled-word"."ColorLayers" ("Id") ON DELETE CASCADE,
    CONSTRAINT "ColorSpans_ColorStyles_FK" FOREIGN KEY ("StyleId") REFERENCES "unshackled-word"."ColorStyles" ("Id")
);

CREATE TABLE IF NOT EXISTS "unshackled-word"."ColorSpanWords"
(
    "SpanId"     int4    NOT NULL,
    "LxxRefId"   int4    NOT NULL,
    "Position"   int4    NOT NULL,
    "Occurrence" int2    NOT NULL,
    "WordHash"   char(8) NOT NULL,
    CONSTRAINT "ColorSpanWords_PK" PRIMARY KEY ("SpanId", "LxxRefId", "Position", "Occurrence"),
    CONSTRAINT "ColorSpanWords_ColorSpans_FK" FOREIGN KEY ("SpanId") REFERENCES "unshackled-word"."ColorSpans" ("Id") ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS "unshackled-word"."ColorSpanGerman"
(
    "SpanId"          int4    NOT NULL,
    "HebRefId"        int4    NOT NULL,
    "PositionInVerse" int4    NOT NULL,
    "Added"           bool    NOT NULL,
    "WordHash"        char(8) NOT NULL,
    CONSTRAINT "ColorSpanGerman_PK" PRIMARY KEY ("SpanId", "HebRefId", "PositionInVerse"),
    CONSTRAINT "ColorSpanGerman_ColorSpans_FK" FOREIGN KEY ("SpanId") REFERENCES "unshackled-word"."ColorSpans" ("Id") ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS "unshackled-word"."ColorBulkTags"
(
    "Id"          int4          GENERATED ALWAYS AS IDENTITY,
    "LayerId"     int4          NOT NULL,
    "StyleId"     int4          NOT NULL,
    "WordClasses" varchar(10)[] NOT NULL DEFAULT '{}',
    "SortOrder"   int2          NOT NULL,
    CONSTRAINT "ColorBulkTags_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "ColorBulkTags_ColorLayers_FK" FOREIGN KEY ("LayerId") REFERENCES "unshackled-word"."ColorLayers" ("Id") ON DELETE CASCADE,
    CONSTRAINT "ColorBulkTags_ColorStyles_FK" FOREIGN KEY ("StyleId") REFERENCES "unshackled-word"."ColorStyles" ("Id"),
    CONSTRAINT "ColorBulkTags_WordClasses_CK" CHECK ("WordClasses" <@ ARRAY['person', 'place', 'people', 'cardinal', 'ordinal']::varchar(10)[])
);

CREATE TABLE IF NOT EXISTS "unshackled-word"."ColorBulkTagKeys"
(
    "BulkTagId"  int4        NOT NULL,
    "StrongsKey" varchar(10) NOT NULL,
    "Excluded"   bool        NOT NULL DEFAULT false,
    CONSTRAINT "ColorBulkTagKeys_PK" PRIMARY KEY ("BulkTagId", "StrongsKey"),
    CONSTRAINT "ColorBulkTagKeys_ColorBulkTags_FK" FOREIGN KEY ("BulkTagId") REFERENCES "unshackled-word"."ColorBulkTags" ("Id") ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS "unshackled-word"."ColorBulkTagExceptions"
(
    "BulkTagId"  int4    NOT NULL,
    "LxxRefId"   int4    NOT NULL,
    "Position"   int4    NOT NULL,
    "Occurrence" int2    NOT NULL,
    "WordHash"   char(8) NOT NULL,
    CONSTRAINT "ColorBulkTagExceptions_PK" PRIMARY KEY ("BulkTagId", "LxxRefId", "Position", "Occurrence"),
    CONSTRAINT "ColorBulkTagExceptions_ColorBulkTags_FK" FOREIGN KEY ("BulkTagId") REFERENCES "unshackled-word"."ColorBulkTags" ("Id") ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS "ColorLayers_CreatorUserId_idx" ON "unshackled-word"."ColorLayers" ("CreatorUserId");
CREATE INDEX IF NOT EXISTS "ColorStyles_LayerId_idx" ON "unshackled-word"."ColorStyles" ("LayerId");
CREATE INDEX IF NOT EXISTS "ColorSpans_Chapter_idx" ON "unshackled-word"."ColorSpans" ("LayerId", "BibleBookId", "Chapter");
CREATE INDEX IF NOT EXISTS "ColorSpans_StyleId_idx" ON "unshackled-word"."ColorSpans" ("StyleId");
CREATE INDEX IF NOT EXISTS "ColorBulkTags_LayerId_idx" ON "unshackled-word"."ColorBulkTags" ("LayerId");
CREATE INDEX IF NOT EXISTS "ColorBulkTags_StyleId_idx" ON "unshackled-word"."ColorBulkTags" ("StyleId");

COMMENT ON TABLE "unshackled-word"."ColorLayers" IS 'Colour codes (roadmap 0044, CC0): public, one shown at a time, edited only by the creator.';
COMMENT ON COLUMN "unshackled-word"."ColorLayers"."SeedKey" IS 'Identity of the layer across installations (seed files).';
COMMENT ON COLUMN "unshackled-word"."ColorLayers"."CreatorUserId" IS 'NULL = imported from the seed, read-only for everybody.';
COMMENT ON COLUMN "unshackled-word"."ColorLayers"."Cc0ConfirmedAt" IS 'When the creator confirmed that the layer is public and CC0; there is no layer without it.';
COMMENT ON COLUMN "unshackled-word"."ColorLayers"."InSeed" IS 'Chosen by a maintainer for the seed export.';
COMMENT ON COLUMN "unshackled-word"."ColorLayers"."HiddenAt" IS 'Set by a maintainer: only the creator and maintainers still see the layer.';
COMMENT ON COLUMN "unshackled-word"."ColorLayers"."UpdatedAt" IS 'Every write to the layer or anything below it sets this.';
COMMENT ON TABLE "unshackled-word"."ColorStyles" IS 'Meaning and look of a colour tag: any combination of marks, each kind at most once, at least one.';
COMMENT ON COLUMN "unshackled-word"."ColorStyles"."Name" IS 'The meaning, shown in the legend.';
COMMENT ON COLUMN "unshackled-word"."ColorStyles"."Background" IS 'Name of a colour token, as in all mark columns: yellow, orange, red, pink, purple, blue, teal, green, brown, grey. NULL = no such mark.';
COMMENT ON COLUMN "unshackled-word"."ColorStyles"."QuotesDouble" IS 'Double instead of single quote marks; only with a colour in Quotes.';
COMMENT ON TABLE "unshackled-word"."ColorSpans" IS 'Reader tags: source words of one chapter that belong together. The style belongs to the same layer (checked in the service).';
COMMENT ON TABLE "unshackled-word"."ColorSpanWords" IS 'STEP words of a reader tag; a row whose WordHash no longer matches is not applied.';
COMMENT ON COLUMN "unshackled-word"."ColorSpanWords"."Position" IS 'PositionInVerse of the STEP word.';
COMMENT ON COLUMN "unshackled-word"."ColorSpanWords"."Occurrence" IS 'As in SpeakerWordTags: 0, or the place among the STEP words with the same reference and position, in id order.';
COMMENT ON TABLE "unshackled-word"."ColorSpanGerman" IS 'Corrections of a reader tag for words of the unrevised Elb1871.';
COMMENT ON COLUMN "unshackled-word"."ColorSpanGerman"."Added" IS 'true = belongs to the tag although the links do not say so; false = left out.';
COMMENT ON TABLE "unshackled-word"."ColorBulkTags" IS 'Rules: tag all words of the given Strong''s keys and word classes, resolved when a chapter is read. The style belongs to the same layer (checked in the service).';
COMMENT ON COLUMN "unshackled-word"."ColorBulkTags"."WordClasses" IS 'person, place, people, cardinal, ordinal.';
COMMENT ON TABLE "unshackled-word"."ColorBulkTagKeys" IS 'Strong''s keys of a rule.';
COMMENT ON COLUMN "unshackled-word"."ColorBulkTagKeys"."StrongsKey" IS 'H4397H, or H4397 for all letters.';
COMMENT ON COLUMN "unshackled-word"."ColorBulkTagKeys"."Excluded" IS 'true = never hit, also within a word class.';
COMMENT ON TABLE "unshackled-word"."ColorBulkTagExceptions" IS 'Single occurrences a rule leaves out; a row whose WordHash no longer matches is not applied.';
