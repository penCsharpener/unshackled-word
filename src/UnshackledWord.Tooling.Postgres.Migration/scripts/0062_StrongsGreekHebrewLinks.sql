-- Greek <-> Hebrew/Aramaic Strong's links of the same word (Sodom G4670 = H5467, Gomorrah G1116 = H6017), derived from the STEP lexicon text.
--   StrongsGreekHebrewLinks   one row per pair of "StepStrongsLexicon" entries. "Source" tells where the pair was read:
--                             'hebrew-text'  the Hebrew entry names the Greek one ("Also named: Sodoma (Σόδομα "Sodom" G4670)"),
--                             'greek-text'   the Greek entry names the Hebrew word ("(Heb. סְדֹם)"), matched to exactly one Hebrew entry by spelling,
--                             'both'         the two agree.
-- Derived data, rebuildable at any time (SeedDb step "strongs-links", StrongsLinkRunner); not part of the repo seed. The ids are those of this
-- installation, so a STEP lexicon re-import that renumbers them must be followed by a rebuild (the cascade empties the table, the step refills it).
--
-- Idempotent: safe to run again.
CREATE TABLE IF NOT EXISTS "unshackled-word"."StrongsGreekHebrewLinks"
(
    "GreekLexiconId"  int4        NOT NULL,
    "HebrewLexiconId" int4        NOT NULL,
    "Source"          varchar(12) NOT NULL,
    CONSTRAINT "StrongsGreekHebrewLinks_PK" PRIMARY KEY ("GreekLexiconId", "HebrewLexiconId"),
    CONSTRAINT "StrongsGreekHebrewLinks_Greek_FK" FOREIGN KEY ("GreekLexiconId") REFERENCES "unshackled-word"."StepStrongsLexicon" ("Id") ON DELETE CASCADE,
    CONSTRAINT "StrongsGreekHebrewLinks_Hebrew_FK" FOREIGN KEY ("HebrewLexiconId") REFERENCES "unshackled-word"."StepStrongsLexicon" ("Id") ON DELETE CASCADE,
    CONSTRAINT "StrongsGreekHebrewLinks_Source_CK" CHECK ("Source" IN ('hebrew-text', 'greek-text', 'both'))
);

-- reads from the Hebrew side (the PK serves reads from the Greek side)
CREATE INDEX IF NOT EXISTS "StrongsGreekHebrewLinks_Hebrew_idx" ON "unshackled-word"."StrongsGreekHebrewLinks" ("HebrewLexiconId");

COMMENT ON TABLE "unshackled-word"."StrongsGreekHebrewLinks" IS 'Greek and Hebrew/Aramaic STEP lexicon entries of the same word (mostly names), read from the lexicon text by SeedDb step strongs-links. Derived, rebuildable.';
COMMENT ON COLUMN "unshackled-word"."StrongsGreekHebrewLinks"."GreekLexiconId" IS 'StepStrongsLexicon.Id of the Greek entry (LanguageId 2).';
COMMENT ON COLUMN "unshackled-word"."StrongsGreekHebrewLinks"."HebrewLexiconId" IS 'StepStrongsLexicon.Id of the Hebrew or Aramaic entry (LanguageId 0 or 1).';
COMMENT ON COLUMN "unshackled-word"."StrongsGreekHebrewLinks"."Source" IS 'hebrew-text | greek-text | both: which entry''s text names the other.';
