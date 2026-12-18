-- Grammar forms per lemma (roadmap 0037, docs/roadmaps/0037-grammar-forms/03-data-model.md, option A).
--   LemmaFormGroups    one lemma group: base Strong's + lemma + part of speech (STEP meaning variants joined), counts per corpus
--   LemmaForms         one row per group x Strong's variant x corpus x code x form key x status, decoded keys as nullable columns
--   LemmaFormRebuilds  one row per rebuild run (scope, counts, error)
-- Derived data: rebuilt by GrammarFormsRebuildService (SeedDb verb grammar-forms) from StepGreekWords (later StepHebrewWords and
-- LxxWordTags); never part of the repo seed. Key values are the stable strings of MorphologyKey (grammar search contract, roadmap 0029).
--
-- Idempotent: safe to run again.

CREATE TABLE IF NOT EXISTS "unshackled-word"."LemmaFormGroups"
(
    "Id"                 int4          GENERATED ALWAYS AS IDENTITY,
    "Language"           varchar(3)    NOT NULL,
    "LemmaKey"           varchar(120)  NOT NULL,
    "BaseStrongs"        varchar(10)   NOT NULL,
    "Lemma"              varchar(100)  NOT NULL,
    "LemmaNoDiacritics"  varchar(100)  NOT NULL,
    "Transliteration"    varchar(100)  NOT NULL,
    "Gloss"              varchar(200)  NOT NULL,
    "PartOfSpeech"       varchar(20)   NOT NULL,
    "Variants"           varchar(20)[] NOT NULL,
    "CountNt"            int4          NOT NULL DEFAULT 0,
    "CountOt"            int4          NOT NULL DEFAULT 0,
    "CountLxxConfirmed"  int4          NOT NULL DEFAULT 0,
    "CountLxxProposed"   int4          NOT NULL DEFAULT 0,
    CONSTRAINT "LemmaFormGroups_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "LemmaFormGroups_Key_UQ" UNIQUE ("LemmaKey"),
    CONSTRAINT "LemmaFormGroups_Language_CK" CHECK ("Language" IN ('grc', 'hbo', 'arc'))
);

CREATE TABLE IF NOT EXISTS "unshackled-word"."LemmaForms"
(
    "Id"            int4           GENERATED ALWAYS AS IDENTITY,
    "GroupId"       int4           NOT NULL,
    "Strongs"       varchar(20)    NOT NULL,
    "Corpus"        varchar(5)     NOT NULL,
    "Status"        varchar(9)     NOT NULL,
    "Code"          varchar(30)    NOT NULL,
    "ParadigmGroup" varchar(20)    NOT NULL,
    "Tense"         varchar(16)    NULL,
    "Voice"         varchar(16)    NULL,
    "Mood"          varchar(16)    NULL,
    "Person"        varchar(16)    NULL,
    "Number"        varchar(16)    NULL,
    "Gender"        varchar(16)    NULL,
    "Case"          varchar(16)    NULL,
    "Degree"        varchar(16)    NULL,
    "Stem"          varchar(16)    NULL,
    "HebrewForm"    varchar(20)    NULL,
    "State"         varchar(16)    NULL,
    "Suffix"        varchar(4)     NULL,
    "Form"          varchar(100)   NOT NULL,
    "FormKey"       varchar(100)   NOT NULL,
    "Spellings"     varchar(100)[] NOT NULL,
    "Occurrences"   int4           NOT NULL,
    CONSTRAINT "LemmaForms_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "LemmaForms_Group_FK" FOREIGN KEY ("GroupId") REFERENCES "unshackled-word"."LemmaFormGroups" ("Id") ON DELETE CASCADE,
    CONSTRAINT "LemmaForms_UQ" UNIQUE ("GroupId", "Strongs", "Corpus", "Status", "Code", "FormKey"),
    CONSTRAINT "LemmaForms_Corpus_CK" CHECK ("Corpus" IN ('nt', 'ot', 'lxx', 'added')),
    CONSTRAINT "LemmaForms_Status_CK" CHECK ("Status" IN ('confirmed', 'proposed')),
    CONSTRAINT "LemmaForms_ProposedLxx_CK" CHECK ("Status" = 'confirmed' OR "Corpus" = 'lxx'),
    CONSTRAINT "LemmaForms_Occurrences_CK" CHECK (("Corpus" = 'added') = ("Occurrences" = 0)),
    CONSTRAINT "LemmaForms_ParadigmGroup_CK" CHECK ("ParadigmGroup" IN ('finite', 'imperative', 'infinitive', 'participle', 'nominal', 'pronoun', 'article', 'indeclinable')),
    CONSTRAINT "LemmaForms_Tense_CK" CHECK ("Tense" IN ('present', 'imperfect', 'future', 'aorist', 'perfect', 'pluperfect', 'futurePerfect')),
    CONSTRAINT "LemmaForms_Voice_CK" CHECK ("Voice" IN ('active', 'middle', 'passive', 'middleOrPassive')),
    CONSTRAINT "LemmaForms_Mood_CK" CHECK ("Mood" IN ('indicative', 'subjunctive', 'optative', 'imperative', 'infinitive', 'participle')),
    CONSTRAINT "LemmaForms_Person_CK" CHECK ("Person" IN ('first', 'second', 'third')),
    CONSTRAINT "LemmaForms_Number_CK" CHECK ("Number" IN ('singular', 'dual', 'plural')),
    CONSTRAINT "LemmaForms_Gender_CK" CHECK ("Gender" IN ('masculine', 'feminine', 'neuter', 'common')),
    CONSTRAINT "LemmaForms_Case_CK" CHECK ("Case" IN ('nominative', 'genitive', 'dative', 'accusative', 'vocative')),
    CONSTRAINT "LemmaForms_Degree_CK" CHECK ("Degree" IN ('comparative', 'superlative')),
    CONSTRAINT "LemmaForms_Stem_CK" CHECK ("Stem" IN ('qal', 'niphal', 'piel', 'pual', 'hiphil', 'hophal', 'hithpael', 'other')),
    CONSTRAINT "LemmaForms_HebrewForm_CK" CHECK ("HebrewForm" IN ('perfect', 'imperfect', 'sequentialPerfect', 'sequentialImperfect', 'cohortative', 'jussive',
                                                                  'imperative', 'infinitiveAbsolute', 'infinitiveConstruct', 'participleActive', 'participlePassive')),
    CONSTRAINT "LemmaForms_State_CK" CHECK ("State" IN ('absolute', 'construct', 'determined')),
    CONSTRAINT "LemmaForms_Form_CK" CHECK (char_length(btrim("Form")) > 0 AND char_length(btrim("FormKey")) > 0)
);

-- one lemma's rows (the PK and the unique key serve neither the group read nor the ON DELETE CASCADE alone)
CREATE INDEX IF NOT EXISTS "LemmaForms_Group_idx" ON "unshackled-word"."LemmaForms" ("GroupId");

-- lemma picker: prefix search on the lemma without diacritics
CREATE INDEX IF NOT EXISTS "LemmaFormGroups_Search_idx" ON "unshackled-word"."LemmaFormGroups" ("LemmaNoDiacritics" text_pattern_ops);

CREATE TABLE IF NOT EXISTS "unshackled-word"."LemmaFormRebuilds"
(
    "Id"          int4         GENERATED ALWAYS AS IDENTITY,
    "Scope"       varchar(20)  NOT NULL,
    "LemmaKey"    varchar(120) NULL,
    "StartedAt"   timestamptz  NOT NULL DEFAULT now(),
    "FinishedAt"  timestamptz  NULL,
    "Groups"      int4         NULL,
    "Rows"        int4         NULL,
    "Skipped"     int4         NULL,
    "Error"       text         NULL,
    CONSTRAINT "LemmaFormRebuilds_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "LemmaFormRebuilds_Scope_CK" CHECK ("Scope" IN ('all', 'lemma')),
    CONSTRAINT "LemmaFormRebuilds_LemmaKey_CK" CHECK (("Scope" = 'lemma') = ("LemmaKey" IS NOT NULL))
);

-- status card: the latest run
CREATE INDEX IF NOT EXISTS "LemmaFormRebuilds_StartedAt_idx" ON "unshackled-word"."LemmaFormRebuilds" ("StartedAt" DESC);

COMMENT ON TABLE "unshackled-word"."LemmaFormGroups" IS 'Lemma groups of the Grammatik page (roadmap 0037). Derived: rebuilt by GrammarFormsRebuildService, never seeded.';
COMMENT ON COLUMN "unshackled-word"."LemmaFormGroups"."LemmaKey" IS 'Base Strong''s + lemma (''G3089 λύω''); a group whose base number and lemma also occur with a less frequent part of speech gets ''G2453 Ἰουδαῖος (adjective)'' for that one.';
COMMENT ON COLUMN "unshackled-word"."LemmaFormGroups"."Variants" IS 'Disambiguated Strong''s numbers in the group (STEP meaning variants: H6965B, H6965H, ...).';
COMMENT ON COLUMN "unshackled-word"."LemmaFormGroups"."PartOfSpeech" IS 'MorphologyKey part of speech of the group (verb, noun, adjective, ...).';
COMMENT ON COLUMN "unshackled-word"."LemmaForms"."Strongs" IS 'Disambiguated Strong''s number of the variant (G3089, H6965I).';
COMMENT ON COLUMN "unshackled-word"."LemmaForms"."Corpus" IS 'nt | ot | lxx | added (copied from LemmaFormAdditions, roadmap 0037.4).';
COMMENT ON COLUMN "unshackled-word"."LemmaForms"."Status" IS 'confirmed | proposed (proposed only for lxx).';
COMMENT ON COLUMN "unshackled-word"."LemmaForms"."Code" IS 'Morphology code: Robinson (V-AAI-3S) or the root segment of the Hebrew grammar code (Vqw3mp).';
COMMENT ON COLUMN "unshackled-word"."LemmaForms"."Form" IS 'Most frequent spelling of the form key, punctuation removed, NFC.';
COMMENT ON COLUMN "unshackled-word"."LemmaForms"."FormKey" IS 'FormKeyNormalizer: lowercase, grave to acute, no punctuation; Hebrew also without accents.';
COMMENT ON COLUMN "unshackled-word"."LemmaForms"."Spellings" IS 'Other spellings with the same form key (capitalised, grave accent), most frequent first.';
COMMENT ON COLUMN "unshackled-word"."LemmaForms"."Suffix" IS 'Hebrew pronominal suffix PGN (3ms); NULL for Greek.';
COMMENT ON TABLE "unshackled-word"."LemmaFormRebuilds" IS 'One row per rebuild of LemmaForms (roadmap 0037): scope, counts, skipped words (code or form not decodable), error.';
