-- German gloss of a Grammatik lemma group (roadmap 0037 follow-up): the lemma search read it per group through a subquery on
-- VocabStrongs/VocabMeanings (~165 ms); now it is stored. Rule: the first accepted VocabMeanings row (lowest "Rank") of the group's
-- base Strong's number. GrammarFormsRepository refreshes it after every rebuild (full: all groups, per lemma: its groups).
--
-- Idempotent: safe to run again.

ALTER TABLE "unshackled-word"."LemmaFormGroups"
    ADD COLUMN IF NOT EXISTS "GlossDe" varchar(80) NULL;

COMMENT ON COLUMN "unshackled-word"."LemmaFormGroups"."GlossDe" IS 'German gloss: first accepted VocabMeanings row (lowest Rank) of BaseStrongs; refreshed by every rebuild.';

UPDATE "unshackled-word"."LemmaFormGroups" g
SET "GlossDe" = x."GlossDe"
FROM (
         SELECT g2."Id"
              , (
                    SELECT m."German"
                    FROM "unshackled-word"."VocabStrongs" vs
                        JOIN "unshackled-word"."VocabMeanings" m ON m."VocabEntryId" = vs."VocabEntryId"
                    WHERE 1=1
                        AND vs."StrongsKey" = g2."BaseStrongs"
                        AND m."IsAccepted"
                    ORDER BY m."Rank", m."Id"
                    LIMIT 1
                ) AS "GlossDe"
         FROM "unshackled-word"."LemmaFormGroups" g2
     ) x
WHERE 1=1
    AND g."Id" = x."Id"
    AND g."GlossDe" IS DISTINCT FROM x."GlossDe";
