-- Where the places of the Bible lie (roadmap 0048.1, docs/roadmaps/0048-place-locations/05-data-model-and-api.md).
--   GeoPlaces           places of the dataset that at least one verse is matched to
--   GeoPlaceCandidates  the locations proposed for a place, best first
--   GeoPlaceVerses      which dataset place a STEP place is in which verse
--   GeoImports          one row per import, with the counts of its report
-- All are filled by the setup step "place-locations".
--
-- Licence of the data: openbibleinfo/Bible-Geocoding-Data (CC BY 4.0, OpenBible.info), selected and changed. Downloaded on the fly, a rebuildable
-- cache, never part of the repo seed and not CC0. Coordinates taken from OpenStreetMap (ODbL) are left out.
--
-- Idempotent: safe to run again.

CREATE TABLE IF NOT EXISTS "unshackled-word"."GeoPlaces"
(
    "Id"           varchar(10)      NOT NULL,
    "Name"         varchar(100)     NOT NULL,
    "UrlSlug"      varchar(100)     NOT NULL,
    "Type"         varchar(50)      NULL,
    "Certainty"    varchar(10)      NOT NULL,
    "ModernName"   varchar(100)     NULL,
    "Longitude"    double precision NULL,
    "Latitude"     double precision NULL,
    "PointKind"    varchar(10)      NULL,
    "RadiusMeters" int4             NULL,
    CONSTRAINT "GeoPlaces_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "GeoPlaces_Certainty_CK" CHECK ("Certainty" IN ('secure', 'disputed', 'unknown')),
    CONSTRAINT "GeoPlaces_PointKind_CK" CHECK ("PointKind" IN ('point', 'settlement', 'center', 'region')),
    CONSTRAINT "GeoPlaces_Point_CK" CHECK (num_nonnulls("Longitude", "Latitude", "PointKind") = CASE WHEN "Certainty" = 'secure' THEN 3 ELSE 0 END),
    CONSTRAINT "GeoPlaces_Radius_CK" CHECK ("RadiusMeters" IS NULL OR ("RadiusMeters" > 0 AND "Certainty" = 'secure')),
    CONSTRAINT "GeoPlaces_Range_CK" CHECK ("Longitude" BETWEEN -180 AND 180 AND "Latitude" BETWEEN -90 AND 90)
);

CREATE TABLE IF NOT EXISTS "unshackled-word"."GeoPlaceCandidates"
(
    "GeoPlaceId" varchar(10)  NOT NULL,
    "Position"   int4         NOT NULL,
    "ModernName" varchar(100) NOT NULL,
    "Score"      int4         NOT NULL,
    CONSTRAINT "GeoPlaceCandidates_PK" PRIMARY KEY ("GeoPlaceId", "Position"),
    CONSTRAINT "GeoPlaceCandidates_GeoPlaces_FK" FOREIGN KEY ("GeoPlaceId") REFERENCES "unshackled-word"."GeoPlaces" ("Id") ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS "unshackled-word"."GeoPlaceVerses"
(
    "StepStrongs" varchar(20) NOT NULL,
    "HebRefId"    int4        NOT NULL,
    "LxxRefId"    int4        NOT NULL,
    "GeoPlaceId"  varchar(10) NOT NULL,
    CONSTRAINT "GeoPlaceVerses_PK" PRIMARY KEY ("StepStrongs", "HebRefId", "LxxRefId"),
    CONSTRAINT "GeoPlaceVerses_GeoPlaces_FK" FOREIGN KEY ("GeoPlaceId") REFERENCES "unshackled-word"."GeoPlaces" ("Id") ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS "GeoPlaceVerses_HebRefId_IX" ON "unshackled-word"."GeoPlaceVerses" ("HebRefId");
CREATE INDEX IF NOT EXISTS "GeoPlaceVerses_GeoPlaceId_IX" ON "unshackled-word"."GeoPlaceVerses" ("GeoPlaceId");

CREATE TABLE IF NOT EXISTS "unshackled-word"."GeoImports"
(
    "Id"                       int4        NOT NULL GENERATED ALWAYS AS IDENTITY,
    "Commit"                   varchar(64) NOT NULL,
    "StepFileHash"             varchar(64) NOT NULL,
    "RuleVersion"              int4        NOT NULL,
    "ImportedAt"               timestamptz NOT NULL DEFAULT now(),
    "Pairs"                    int4        NOT NULL,
    "Matches"                  int4        NOT NULL,
    "SkippedNoCandidate"       int4        NOT NULL,
    "SkippedContradiction"     int4        NOT NULL,
    "SkippedVerseNotListed"    int4        NOT NULL,
    "SkippedSeveralCandidates" int4        NOT NULL,
    "SkippedRivalClaim"        int4        NOT NULL,
    "SkippedNameDiffers"       int4        NOT NULL,
    "PointsDropped"            int4        NOT NULL,
    CONSTRAINT "GeoImports_PK" PRIMARY KEY ("Id")
);

COMMENT ON TABLE "unshackled-word"."GeoPlaces" IS 'Bible places of OpenBible.info (CC BY 4.0, selected and changed); rebuildable cache, never in the seed (roadmap 0048).';
COMMENT ON COLUMN "unshackled-word"."GeoPlaces"."Id" IS 'Id of the dataset, such as aea17b7.';
COMMENT ON COLUMN "unshackled-word"."GeoPlaces"."Certainty" IS 'secure: one identification clearly leads; disputed: it does not; unknown: no usable point.';
COMMENT ON COLUMN "unshackled-word"."GeoPlaces"."ModernName" IS 'Set for a secure place, also when its point was left out because it comes from OpenStreetMap (then Certainty is unknown).';
COMMENT ON COLUMN "unshackled-word"."GeoPlaces"."PointKind" IS 'point; settlement: somewhere in it; center: of a search area with RadiusMeters; region: representative point of a region or river.';
COMMENT ON TABLE "unshackled-word"."GeoPlaceCandidates" IS 'Locations proposed for a place of OpenBible.info, best first; no coordinates on purpose.';
COMMENT ON COLUMN "unshackled-word"."GeoPlaceCandidates"."Score" IS 'time_total of the dataset: 500 reads as 50 % confidence.';
COMMENT ON TABLE "unshackled-word"."GeoPlaceVerses" IS 'Dataset place a STEP place is in one verse; only certain matches.';
COMMENT ON COLUMN "unshackled-word"."GeoPlaceVerses"."StepStrongs" IS 'StepPlaceLexicon.Strongs; no foreign key, a new STEP import replaces those rows.';
COMMENT ON COLUMN "unshackled-word"."GeoPlaceVerses"."HebRefId" IS 'Verse in the counting of the reader.';
COMMENT ON COLUMN "unshackled-word"."GeoPlaceVerses"."LxxRefId" IS 'Verse in the English counting of the sources.';
COMMENT ON TABLE "unshackled-word"."GeoImports" IS 'One row per import of the step place-locations. Skip counts are pairs of STEP place and verse.';
COMMENT ON COLUMN "unshackled-word"."GeoImports"."RuleVersion" IS 'PlaceMatcher.RuleVersion: a changed matching rule imports again.';
