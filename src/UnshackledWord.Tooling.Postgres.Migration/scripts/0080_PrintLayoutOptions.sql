-- More settings of a printed edition (roadmap 0040, docs/roadmaps/0040-book-view/04-print-editions.md).
--   BookStart             also 'newRightPage'
--   ChapterInMargin       chapter numbers stand in the margin like verse numbers instead of over two lines of the text
--   IndentParagraphs      the first line of a recorded paragraph is indented
--   VersePerLineChapters  chapters in which every verse starts a new line, as sorted ranges of book * 1000 + chapter: '19001-19150 20010-20029'
--
-- Idempotent: safe to run again.

ALTER TABLE "unshackled-word"."PrintLayouts"
    ALTER COLUMN "BookStart" TYPE varchar(12),
    ADD COLUMN IF NOT EXISTS "ChapterInMargin" bool NOT NULL DEFAULT false,
    ADD COLUMN IF NOT EXISTS "IndentParagraphs" bool NOT NULL DEFAULT false,
    ADD COLUMN IF NOT EXISTS "VersePerLineChapters" text NOT NULL DEFAULT '';

ALTER TABLE "unshackled-word"."PrintLayouts" DROP CONSTRAINT IF EXISTS "PrintLayouts_BookStart_CK";
ALTER TABLE "unshackled-word"."PrintLayouts"
    ADD CONSTRAINT "PrintLayouts_BookStart_CK" CHECK ("BookStart" IN ('continuous', 'newPage', 'newLeftPage', 'newRightPage'));

ALTER TABLE "unshackled-word"."PrintLayouts" DROP CONSTRAINT IF EXISTS "PrintLayouts_VersePerLineChapters_CK";
ALTER TABLE "unshackled-word"."PrintLayouts"
    ADD CONSTRAINT "PrintLayouts_VersePerLineChapters_CK"
        CHECK ("VersePerLineChapters" ~ '^([0-9]{4,5}(-[0-9]{4,5})?( [0-9]{4,5}(-[0-9]{4,5})?)*)?$');
