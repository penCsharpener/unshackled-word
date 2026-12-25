-- Who speaks (roadmap 0041.2, docs/roadmaps/0041-speaker-colors/03-import-and-model.md).
--   Speakers            one person or group that speaks, with German and English name and the fixed colour rank
--   SpeakerSourceNames  names of the downloaded data; several names can mean one speaker
-- Filled by the setup step "speakers" from assets/seed/speakers (upsert by "Key", ids never change).
--
-- Idempotent: safe to run again.

CREATE TABLE IF NOT EXISTS "unshackled-word"."Speakers"
(
    "Id"        int4         GENERATED ALWAYS AS IDENTITY,
    "Key"       varchar(80)  NOT NULL,
    "NameDe"    varchar(120) NOT NULL,
    "NameEn"    varchar(120) NOT NULL,
    "ColorRank" int4         NULL,
    CONSTRAINT "Speakers_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "Speakers_Key_UQ" UNIQUE ("Key"),
    -- deferred: an import may move ranks between speakers within its transaction
    CONSTRAINT "Speakers_ColorRank_UQ" UNIQUE ("ColorRank") DEFERRABLE INITIALLY DEFERRED
);

CREATE TABLE IF NOT EXISTS "unshackled-word"."SpeakerSourceNames"
(
    "SourceName" varchar(150) NOT NULL,
    "SpeakerId"  int4         NOT NULL,
    CONSTRAINT "SpeakerSourceNames_PK" PRIMARY KEY ("SourceName"),
    CONSTRAINT "SpeakerSourceNames_Speakers_FK" FOREIGN KEY ("SpeakerId") REFERENCES "unshackled-word"."Speakers" ("Id")
);

COMMENT ON TABLE "unshackled-word"."Speakers" IS 'Speakers of the Bible text (roadmap 0041): one row per person or group.';
COMMENT ON COLUMN "unshackled-word"."Speakers"."Key" IS 'Stable text key (jesus, moses), used in the seed files; never changes.';
COMMENT ON COLUMN "unshackled-word"."Speakers"."ColorRank" IS 'Fixed order for the colours: 0 = most words after Jesus; NULL = Jesus, who is always red. Set in the seed file, not recomputed.';
COMMENT ON TABLE "unshackled-word"."SpeakerSourceNames" IS 'Speaker names of the downloaded data (Clear-Bible speaker-quotations, Glyssen) and the speaker each one means.';
