-- Revelation 22:21: the word import dropped the last line of the Elb1871 export, so the verse had text but no words (roadmap 0038.1b).
-- Adds the words with the ids a fresh import gives them. No-op on an empty database and where the words exist. Mapping and morphology of the
-- verse are already in assets/seed and assets/Elb1871Mappings and come with the next import ("Importe").
WITH "NewWords" ("Position", "InContext", "Plain") AS (
    VALUES (1, 'Die', 'Die')
         , (2, 'Gnade', 'Gnade')
         , (3, 'des', 'des')
         , (4, 'Herrn', 'Herrn')
         , (5, 'Jesu', 'Jesu')
         , (6, 'Christi', 'Christi')
         , (7, 'sei', 'sei')
         , (8, 'mit', 'mit')
         , (9, 'allen', 'allen')
         , (10, 'Heiligen!', 'Heiligen')
)
INSERT INTO "unshackled-word"."Elb1871Words" ("Id", "BibleBookId", "Chapter", "Verse", "HebRefId", "PositionInVerse", "WordInContext", "PlainWord")
SELECT (SELECT max("Id") FROM "unshackled-word"."Elb1871Words") + n."Position", 66, 22, 21, 66022021, n."Position", n."InContext", n."Plain"
FROM "NewWords" n
WHERE EXISTS (SELECT 1 FROM "unshackled-word"."Elb1871Words" WHERE "HebRefId" = 66022020)
  AND NOT EXISTS (SELECT 1 FROM "unshackled-word"."Elb1871Words" WHERE "HebRefId" = 66022021);

SELECT setval('"unshackled-word"."Elb1871Words_Id_seq"', greatest(max(w."Id"), (SELECT last_value FROM "unshackled-word"."Elb1871Words_Id_seq")))
FROM "unshackled-word"."Elb1871Words" w
HAVING max(w."Id") IS NOT NULL;
