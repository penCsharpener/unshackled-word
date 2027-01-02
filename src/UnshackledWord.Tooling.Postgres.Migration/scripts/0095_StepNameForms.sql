-- The Strong's numbers of all forms of a person or place in TIPNR. The lexicon tables keep only the main one, which is mostly the
-- Hebrew one, so the Greek words of the New Testament found nothing. "LexiconId" is the id in the table named by "Kind".
-- Filled by the import of the STEP names (step-lexicon).
--
-- Idempotent: safe to run again.

CREATE TABLE IF NOT EXISTS "unshackled-word"."StepNameForms"
(
    "Kind"      varchar(10) NOT NULL,
    "LexiconId" integer     NOT NULL,
    "Strongs"   varchar(20) NOT NULL,
    CONSTRAINT "StepNameForms_PK" PRIMARY KEY ("Strongs", "Kind", "LexiconId"),
    CONSTRAINT "StepNameForms_Kind_CK" CHECK ("Kind" IN ('person', 'place'))
);
