-- Review status of added forms (roadmap 0037.10, docs/roadmaps/0037-grammar-forms/03-data-model.md "Review status for added forms").
--   LemmaFormAdditions.Status      proposed | confirmed | rejected; existing rows are confirmed. Only confirmed rows are copied into LemmaForms
--                                  (Corpus = 'added'); proposals are shown to maintainers only, a rejected row keeps blocking the same form.
--   LemmaFormAdditions.Origin      ai | human; existing rows are human. Named Origin because "Source" (0068) already holds the free-text
--                                  reason ('Standardparadigma der Grammatiken').
--   LemmaFormAdditions.AgentRunId  the form-fill run that proposed it (row 0037.11); SET NULL when the run is deleted.
--   AgentRuns Mode                 new mode 'form-fill' (prompt form-fill-v1, row 0037.11).
--
-- Idempotent: safe to run again.

ALTER TABLE "unshackled-word"."LemmaFormAdditions"
    ADD COLUMN IF NOT EXISTS "Status"     varchar(9) NOT NULL DEFAULT 'confirmed',
    ADD COLUMN IF NOT EXISTS "Origin"     varchar(5) NOT NULL DEFAULT 'human',
    ADD COLUMN IF NOT EXISTS "AgentRunId" int4       NULL;

ALTER TABLE "unshackled-word"."LemmaFormAdditions"
    DROP CONSTRAINT IF EXISTS "LemmaFormAdditions_Status_CK",
    DROP CONSTRAINT IF EXISTS "LemmaFormAdditions_Origin_CK",
    DROP CONSTRAINT IF EXISTS "LemmaFormAdditions_Run_FK";

ALTER TABLE "unshackled-word"."LemmaFormAdditions"
    ADD CONSTRAINT "LemmaFormAdditions_Status_CK" CHECK ("Status" IN ('proposed', 'confirmed', 'rejected')),
    ADD CONSTRAINT "LemmaFormAdditions_Origin_CK" CHECK ("Origin" IN ('ai', 'human')),
    ADD CONSTRAINT "LemmaFormAdditions_Run_FK" FOREIGN KEY ("AgentRunId") REFERENCES "unshackled-word"."AgentRuns" ("Id") ON DELETE SET NULL;

CREATE INDEX IF NOT EXISTS "LemmaFormAdditions_Run_idx" ON "unshackled-word"."LemmaFormAdditions" ("AgentRunId");
CREATE INDEX IF NOT EXISTS "LemmaFormAdditions_Proposed_idx" ON "unshackled-word"."LemmaFormAdditions" ("LemmaKey") WHERE "Status" = 'proposed';

COMMENT ON COLUMN "unshackled-word"."LemmaFormAdditions"."Status" IS 'proposed = waits for review (AI, maintainers only); confirmed = public, copied into LemmaForms as added; rejected = a maintainer rejected it (blocks the same form from being proposed again).';
COMMENT ON COLUMN "unshackled-word"."LemmaFormAdditions"."Origin" IS 'ai = written by a form-fill run; human = added or edited by a maintainer. Runs never touch confirmed rows.';
COMMENT ON COLUMN "unshackled-word"."LemmaFormAdditions"."AgentRunId" IS 'The form-fill run that proposed it; NULL for human additions and seed imports.';

ALTER TABLE "unshackled-word"."AgentRuns"
    DROP CONSTRAINT IF EXISTS "AgentRuns_Mode_CK";

ALTER TABLE "unshackled-word"."AgentRuns"
    ADD CONSTRAINT "AgentRuns_Mode_CK" CHECK ("Mode" IN ('fill-open', 'redo', 'lemma', 'vocab-form', 'lxx-tag', 'vocab-root', 'composition', 'strongs-german', 'form-gloss', 'form-fill'));

COMMENT ON COLUMN "unshackled-word"."AgentRuns"."Mode" IS 'fill-open = only German words without a mapping; redo = replace the existing links of the range by a proposal; lemma = links fixed, lemmas/roles/morphemes/part lemmas decided (roadmap 0018); vocab-form = dictionary forms of vocab entries (roadmap 0022.13; BibleBookId = VocabCourses.Id, From/ToHebRefId = frequency rank range); lxx-tag = lemma, Strong''s, morphology and Hebrew links of LXX words (roadmap 0028.7; From/ToHebRefId = Rahlfs BBCCCVVV range); vocab-root = roots and stripped prepositions of vocab entries (roadmap 0030.3; BibleBookId = VocabCourses.Id, From/ToHebRefId = frequency rank range); composition = word composition of Strong''s entries (roadmap 0034; BibleBookId = lexicon LanguageId, From/ToHebRefId = priority rank range); strongs-german = German translation of Strong''s lexicon/dictionary texts (roadmap 0036; BibleBookId = 0, FromHebRefId = 1, ToHebRefId = entry cap); form-gloss = German glosses of the Grammatik forms (roadmap 0037.7; BibleBookId = language × 100 + part of speech index (FormGlossSelection), FromHebRefId = 1, ToHebRefId = lemma group cap); form-fill = proposed added forms for empty slots of chosen tables (roadmap 0037.11).';
