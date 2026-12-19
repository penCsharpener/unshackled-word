-- German glosses of the Grammatik forms (roadmap 0037.7, docs/roadmaps/0037-grammar-forms/03-data-model.md "German glosses").
--   LemmaFormGlosses         one German gloss per lemma group × code (× Hebrew suffix): 'er/sie/es löste' for G3089 λύω V-AAI-3S. Content, seeded later
--                            (0037.8). Keyed by LemmaKey without FK to the derived LemmaFormGroups, so a rebuild never loses reviewed glosses.
--   AgentRuns Mode           new mode 'form-gloss' (prompt form-gloss-v1): one call per lemma group, one gloss per code found.
--   LemmaFormGlossRunItems   run report: answers the validator rejected (missing, extra or empty glosses), never stored as gloss.
--
-- Idempotent: safe to run again.

CREATE TABLE IF NOT EXISTS "unshackled-word"."LemmaFormGlosses"
(
    "LemmaKey"    varchar(120) NOT NULL,
    "Code"        varchar(30)  NOT NULL,
    "Suffix"      varchar(4)   NOT NULL DEFAULT '',
    "Gloss"       varchar(200) NOT NULL,
    "Status"      varchar(9)   NOT NULL,
    "Source"      varchar(6)   NOT NULL,
    "UserId"      int4         NULL,
    "AgentRunId"  int4         NULL,
    "UpdatedAt"   timestamptz  NOT NULL DEFAULT now(),
    CONSTRAINT "LemmaFormGlosses_PK" PRIMARY KEY ("LemmaKey", "Code", "Suffix"),
    CONSTRAINT "LemmaFormGlosses_Users_FK" FOREIGN KEY ("UserId") REFERENCES "unshackled-word"."Users" ("Id"),
    CONSTRAINT "LemmaFormGlosses_Run_FK" FOREIGN KEY ("AgentRunId") REFERENCES "unshackled-word"."AgentRuns" ("Id") ON DELETE SET NULL,
    CONSTRAINT "LemmaFormGlosses_Status_CK" CHECK ("Status" IN ('proposed', 'confirmed', 'rejected')),
    CONSTRAINT "LemmaFormGlosses_Source_CK" CHECK ("Source" IN ('ai', 'human')),
    CONSTRAINT "LemmaFormGlosses_Gloss_CK" CHECK (char_length(btrim("Gloss")) > 0)
);

CREATE INDEX IF NOT EXISTS "LemmaFormGlosses_Run_idx" ON "unshackled-word"."LemmaFormGlosses" ("AgentRunId");

COMMENT ON TABLE "unshackled-word"."LemmaFormGlosses" IS 'German gloss per lemma group × code of the Grammatik page (roadmap 0037.7); proposed by AI runs of mode form-gloss, confirmed by a maintainer. Public sees only confirmed glosses (0037.8).';
COMMENT ON COLUMN "unshackled-word"."LemmaFormGlosses"."LemmaKey" IS 'LemmaFormGroups.LemmaKey (''G3089 λύω''); no FK: the groups are derived and rebuilt. A gloss whose code no longer occurs is kept (orphaned).';
COMMENT ON COLUMN "unshackled-word"."LemmaFormGlosses"."Code" IS 'Robinson code (V-AAI-3S) or the root segment of the Hebrew grammar code (Vqp3ms), as in LemmaForms.';
COMMENT ON COLUMN "unshackled-word"."LemmaFormGlosses"."Suffix" IS 'Hebrew pronominal suffix PGN (3ms); empty for Greek and forms without suffix.';
COMMENT ON COLUMN "unshackled-word"."LemmaFormGlosses"."Gloss" IS 'Plain German rendering of the form: ''er/sie/es löste'', ''gelöst habend (Pl. m. Nom.)''.';
COMMENT ON COLUMN "unshackled-word"."LemmaFormGlosses"."Status" IS 'proposed = waits for review (AI); confirmed = public; rejected = a maintainer rejected it (a later run may propose again).';
COMMENT ON COLUMN "unshackled-word"."LemmaFormGlosses"."Source" IS 'ai = written by a form-gloss run; human = typed or edited by a maintainer. Runs never overwrite confirmed or human glosses.';
COMMENT ON COLUMN "unshackled-word"."LemmaFormGlosses"."UserId" IS 'The AI user of the run or the maintainer who wrote or reviewed it; NULL after a seed import.';
COMMENT ON COLUMN "unshackled-word"."LemmaFormGlosses"."AgentRunId" IS 'The form-gloss run that proposed it; NULL for human glosses and seed imports.';

ALTER TABLE "unshackled-word"."AgentRuns"
    DROP CONSTRAINT IF EXISTS "AgentRuns_Mode_CK";

ALTER TABLE "unshackled-word"."AgentRuns"
    ADD CONSTRAINT "AgentRuns_Mode_CK" CHECK ("Mode" IN ('fill-open', 'redo', 'lemma', 'vocab-form', 'lxx-tag', 'vocab-root', 'composition', 'strongs-german', 'form-gloss'));

COMMENT ON COLUMN "unshackled-word"."AgentRuns"."Mode" IS 'fill-open = only German words without a mapping; redo = replace the existing links of the range by a proposal; lemma = links fixed, lemmas/roles/morphemes/part lemmas decided (roadmap 0018); vocab-form = dictionary forms of vocab entries (roadmap 0022.13; BibleBookId = VocabCourses.Id, From/ToHebRefId = frequency rank range); lxx-tag = lemma, Strong''s, morphology and Hebrew links of LXX words (roadmap 0028.7; From/ToHebRefId = Rahlfs BBCCCVVV range); vocab-root = roots and stripped prepositions of vocab entries (roadmap 0030.3; BibleBookId = VocabCourses.Id, From/ToHebRefId = frequency rank range); composition = word composition of Strong''s entries (roadmap 0034; BibleBookId = lexicon LanguageId, From/ToHebRefId = priority rank range); strongs-german = German translation of Strong''s lexicon/dictionary texts (roadmap 0036; BibleBookId = 0, FromHebRefId = 1, ToHebRefId = entry cap); form-gloss = German glosses of the Grammatik forms (roadmap 0037.7; BibleBookId = language × 100 + part of speech index (FormGlossSelection), FromHebRefId = 1, ToHebRefId = lemma group cap).';

CREATE TABLE IF NOT EXISTS "unshackled-word"."LemmaFormGlossRunItems"
(
    "Id"          int4         GENERATED ALWAYS AS IDENTITY,
    "AgentRunId"  int4         NOT NULL,
    "LemmaKey"    varchar(120) NOT NULL,
    "Code"        varchar(30)  NOT NULL,
    "Suffix"      varchar(4)   NOT NULL DEFAULT '',
    "Reason"      text         NOT NULL,
    "CreatedAt"   timestamptz  NOT NULL DEFAULT now(),
    CONSTRAINT "LemmaFormGlossRunItems_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "LemmaFormGlossRunItems_Run_FK" FOREIGN KEY ("AgentRunId") REFERENCES "unshackled-word"."AgentRuns" ("Id") ON DELETE CASCADE,
    CONSTRAINT "LemmaFormGlossRunItems_UQ" UNIQUE ("AgentRunId", "LemmaKey", "Code", "Suffix")
);

CREATE INDEX IF NOT EXISTS "LemmaFormGlossRunItems_Key_idx" ON "unshackled-word"."LemmaFormGlossRunItems" ("LemmaKey", "Code", "Suffix");

COMMENT ON TABLE "unshackled-word"."LemmaFormGlossRunItems" IS 'Run report of mode form-gloss (roadmap 0037.7): glosses the validator rejected after the second call, and codes the model answered that were not asked. Accepted answers are the proposed LemmaFormGlosses rows with this AgentRunId; later runs skip the listed codes unless includeRejected.';
COMMENT ON COLUMN "unshackled-word"."LemmaFormGlossRunItems"."Code" IS 'The code asked (or, for an extra answer, the code the model returned, cut to 30 characters).';
COMMENT ON COLUMN "unshackled-word"."LemmaFormGlossRunItems"."Reason" IS 'The validator rule that was broken (missing, extra or empty gloss, ...).';
