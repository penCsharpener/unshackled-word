-- TIPNR holds a summary of 1,328 characters (LORD@Gen.1.1): as long as the note of "StepPersonLexicon".
--
-- Idempotent: safe to run again.

ALTER TABLE "unshackled-word"."StepOtherLexicon"
    ALTER COLUMN "Note" TYPE varchar(2000);
