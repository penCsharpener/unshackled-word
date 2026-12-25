-- Who speaks (roadmap 0041.3, docs/roadmaps/0041-speaker-colors/03-import-and-model.md).
--   SpeakerSourceWords  speaker of every STEP word that stands in a speech or quotation, computed from the downloaded data
--   SpeakerImports      the commit each downloaded source was imported from
-- Both are filled by the setup step "speaker-source" and rebuilt after every STEP word import.
--
-- Licences of the data: speaker spans and word list of Clear-Bible/speaker-quotations (CC BY 4.0, (c) 2023 Clear Bible, Inc), gap filling from
-- sillsdev/Glyssen CharacterVerse.txt (MIT, (c) SIL and Faith Comes By Hearing). Downloaded on the fly, a rebuildable cache, never part of the repo seed.
--
-- Idempotent: safe to run again.

CREATE TABLE IF NOT EXISTS "unshackled-word"."SpeakerSourceWords"
(
    "LxxRefId"      int4       NOT NULL,
    "Position"      int4       NOT NULL,
    "Occurrence"    int2       NOT NULL,
    "SpeakerId"     int4       NULL,
    "AltSpeakerIds" int4[]     NULL,
    "Origin"        varchar(5) NOT NULL,
    -- STEP has a few verses with two words at one position (two Hebrew verses in one English verse, a doubled text in Deuteronomy 30:16)
    CONSTRAINT "SpeakerSourceWords_PK" PRIMARY KEY ("LxxRefId", "Position", "Occurrence"),
    CONSTRAINT "SpeakerSourceWords_Speakers_FK" FOREIGN KEY ("SpeakerId") REFERENCES "unshackled-word"."Speakers" ("Id"),
    CONSTRAINT "SpeakerSourceWords_Origin_CK" CHECK ("Origin" IN ('span', 'verse', 'open'))
);

CREATE TABLE IF NOT EXISTS "unshackled-word"."SpeakerImports"
(
    "Source"     varchar(20) NOT NULL,
    "Commit"     varchar(64) NOT NULL,
    "ImportedAt" timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT "SpeakerImports_PK" PRIMARY KEY ("Source"),
    CONSTRAINT "SpeakerImports_Source_CK" CHECK ("Source" IN ('speaker-quotations', 'glyssen'))
);

COMMENT ON TABLE "unshackled-word"."SpeakerSourceWords" IS 'Speaker per STEP word from Clear-Bible speaker-quotations (CC BY 4.0) and Glyssen (MIT); rebuildable cache, never in the seed (roadmap 0041).';
COMMENT ON COLUMN "unshackled-word"."SpeakerSourceWords"."LxxRefId" IS 'STEP word: verse reference, as in StepGreekWords/StepHebrewWords.';
COMMENT ON COLUMN "unshackled-word"."SpeakerSourceWords"."Position" IS 'STEP word: PositionInVerse.';
COMMENT ON COLUMN "unshackled-word"."SpeakerSourceWords"."Occurrence" IS 'STEP word: 0, or its place among the words with the same reference and position, in id order.';
COMMENT ON COLUMN "unshackled-word"."SpeakerSourceWords"."SpeakerId" IS 'NULL = quoted, but the speaker is open. A word without a row is spoken by nobody (the narrator).';
COMMENT ON COLUMN "unshackled-word"."SpeakerSourceWords"."AltSpeakerIds" IS 'Other speakers the source names for the same words.';
COMMENT ON COLUMN "unshackled-word"."SpeakerSourceWords"."Origin" IS 'span = speaker span of the source; verse = the only speaker Glyssen names for the verse; open = quoted without speaker.';
COMMENT ON TABLE "unshackled-word"."SpeakerImports" IS 'Commit of each downloaded speaker source the cache was built from (roadmap 0041).';
