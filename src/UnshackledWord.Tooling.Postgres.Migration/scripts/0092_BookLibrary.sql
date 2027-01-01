-- Book library and study goals (roadmap 0047.1, docs/roadmaps/0047-book-library/04-data-model.md). The prefix "Library" keeps the tables apart from
-- the books of the Bible.
--   LibraryAuthors       authors, shared by all books
--   LibraryPublishers    publishers, shared by all books
--   LibraryBooks         one printed edition; other page numbers are another entry
--   LibraryBookAuthors   authors of a book in their order
--   LibraryBookIsbns     ISBNs of a book, always 13 digits; an ISBN belongs to one book
--   BookReadings         one user reads one book, with the own page range
--   BookReadingEntries   page ranges read, may overlap
--   StudyGoals           a due date for several readings
--   StudyGoalReadings    readings of a goal
-- An author, publisher or book in use cannot be deleted: the foreign keys to them have no ON DELETE CASCADE.
-- No ON DELETE CASCADE on "Users": users are deactivated, not deleted (roadmap 0020).
-- Extends "AdminLog_Action_CK" (0089) by library_entry_updated, library_entry_deleted and library_entry_merged.
--
-- Idempotent: safe to run again.

CREATE TABLE IF NOT EXISTS "unshackled-word"."LibraryAuthors"
(
    "Id"              int4         GENERATED ALWAYS AS IDENTITY,
    "LastName"        varchar(100) NOT NULL,
    "FirstName"       varchar(100) NULL,
    "Note"            varchar(60)  NULL,
    "CreatedByUserId" int4         NOT NULL,
    CONSTRAINT "LibraryAuthors_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "LibraryAuthors_CreatedBy_FK" FOREIGN KEY ("CreatedByUserId") REFERENCES "unshackled-word"."Users" ("Id"),
    CONSTRAINT "LibraryAuthors_LastName_CK" CHECK (char_length(btrim("LastName")) > 0)
);

CREATE UNIQUE INDEX IF NOT EXISTS "LibraryAuthors_Name_UQ"
    ON "unshackled-word"."LibraryAuthors" (lower("LastName"), lower(coalesce("FirstName", '')), lower(coalesce("Note", '')));

CREATE TABLE IF NOT EXISTS "unshackled-word"."LibraryPublishers"
(
    "Id"              int4         GENERATED ALWAYS AS IDENTITY,
    "Name"            varchar(120) NOT NULL,
    "Place"           varchar(80)  NULL,
    "CreatedByUserId" int4         NOT NULL,
    CONSTRAINT "LibraryPublishers_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "LibraryPublishers_CreatedBy_FK" FOREIGN KEY ("CreatedByUserId") REFERENCES "unshackled-word"."Users" ("Id"),
    CONSTRAINT "LibraryPublishers_Name_CK" CHECK (char_length(btrim("Name")) > 0)
);

CREATE UNIQUE INDEX IF NOT EXISTS "LibraryPublishers_Name_UQ" ON "unshackled-word"."LibraryPublishers" (lower("Name"));

CREATE TABLE IF NOT EXISTS "unshackled-word"."LibraryBooks"
(
    "Id"              int4          GENERATED ALWAYS AS IDENTITY,
    "Title"           varchar(200)  NOT NULL,
    "Subtitle"        varchar(200)  NULL,
    "PublisherId"     int4          NULL,
    "FirstPage"       int4          NOT NULL,
    "LastPage"        int4          NOT NULL,
    "Year"            int2          NULL,
    "Edition"         varchar(40)   NULL,
    "Description"     varchar(1000) NULL,
    "CreatedByUserId" int4          NOT NULL,
    "CreatedAt"       timestamptz   NOT NULL DEFAULT now(),
    "UpdatedAt"       timestamptz   NOT NULL DEFAULT now(),
    CONSTRAINT "LibraryBooks_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "LibraryBooks_LibraryPublishers_FK" FOREIGN KEY ("PublisherId") REFERENCES "unshackled-word"."LibraryPublishers" ("Id"),
    CONSTRAINT "LibraryBooks_CreatedBy_FK" FOREIGN KEY ("CreatedByUserId") REFERENCES "unshackled-word"."Users" ("Id"),
    CONSTRAINT "LibraryBooks_Title_CK" CHECK (char_length(btrim("Title")) > 0),
    CONSTRAINT "LibraryBooks_Pages_CK" CHECK ("FirstPage" >= 1 AND "LastPage" >= "FirstPage" AND "LastPage" <= 10000)
);

CREATE INDEX IF NOT EXISTS "LibraryBooks_PublisherId_idx" ON "unshackled-word"."LibraryBooks" ("PublisherId");

CREATE TABLE IF NOT EXISTS "unshackled-word"."LibraryBookAuthors"
(
    "BookId"   int4 NOT NULL,
    "AuthorId" int4 NOT NULL,
    "Position" int2 NOT NULL,
    CONSTRAINT "LibraryBookAuthors_PK" PRIMARY KEY ("BookId", "AuthorId"),
    CONSTRAINT "LibraryBookAuthors_LibraryBooks_FK" FOREIGN KEY ("BookId") REFERENCES "unshackled-word"."LibraryBooks" ("Id") ON DELETE CASCADE,
    CONSTRAINT "LibraryBookAuthors_LibraryAuthors_FK" FOREIGN KEY ("AuthorId") REFERENCES "unshackled-word"."LibraryAuthors" ("Id")
);

CREATE INDEX IF NOT EXISTS "LibraryBookAuthors_AuthorId_idx" ON "unshackled-word"."LibraryBookAuthors" ("AuthorId");

CREATE TABLE IF NOT EXISTS "unshackled-word"."LibraryBookIsbns"
(
    "Isbn13" char(13) NOT NULL,
    "BookId" int4     NOT NULL,
    CONSTRAINT "LibraryBookIsbns_PK" PRIMARY KEY ("Isbn13"),
    CONSTRAINT "LibraryBookIsbns_LibraryBooks_FK" FOREIGN KEY ("BookId") REFERENCES "unshackled-word"."LibraryBooks" ("Id") ON DELETE CASCADE,
    CONSTRAINT "LibraryBookIsbns_Isbn13_CK" CHECK ("Isbn13" ~ '^97[89][0-9]{10}$')
);

CREATE INDEX IF NOT EXISTS "LibraryBookIsbns_BookId_idx" ON "unshackled-word"."LibraryBookIsbns" ("BookId");

CREATE TABLE IF NOT EXISTS "unshackled-word"."BookReadings"
(
    "Id"        int4        GENERATED ALWAYS AS IDENTITY,
    "UserId"    int4        NOT NULL,
    "BookId"    int4        NOT NULL,
    "FromPage"  int4        NOT NULL,
    "ToPage"    int4        NOT NULL,
    "DueDate"   date        NULL,
    "State"     varchar(9)  NOT NULL DEFAULT 'open',
    "ClosedOn"  date        NULL,
    "CreatedAt" timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT "BookReadings_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "BookReadings_Users_FK" FOREIGN KEY ("UserId") REFERENCES "unshackled-word"."Users" ("Id"),
    CONSTRAINT "BookReadings_LibraryBooks_FK" FOREIGN KEY ("BookId") REFERENCES "unshackled-word"."LibraryBooks" ("Id"),
    CONSTRAINT "BookReadings_Pages_CK" CHECK ("FromPage" >= 1 AND "ToPage" >= "FromPage" AND "ToPage" <= 10000),
    CONSTRAINT "BookReadings_State_CK" CHECK ("State" IN ('open', 'finished', 'abandoned'))
);

-- a book can be read again, but only one reading of it is open at a time
CREATE UNIQUE INDEX IF NOT EXISTS "BookReadings_Open_UQ" ON "unshackled-word"."BookReadings" ("UserId", "BookId") WHERE "State" = 'open';

CREATE INDEX IF NOT EXISTS "BookReadings_UserId_idx" ON "unshackled-word"."BookReadings" ("UserId");

CREATE INDEX IF NOT EXISTS "BookReadings_BookId_idx" ON "unshackled-word"."BookReadings" ("BookId");

CREATE TABLE IF NOT EXISTS "unshackled-word"."BookReadingEntries"
(
    "Id"        int4        GENERATED ALWAYS AS IDENTITY,
    "ReadingId" int4        NOT NULL,
    "ReadOn"    date        NULL,
    "FromPage"  int4        NOT NULL,
    "ToPage"    int4        NOT NULL,
    "CreatedAt" timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT "BookReadingEntries_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "BookReadingEntries_BookReadings_FK" FOREIGN KEY ("ReadingId") REFERENCES "unshackled-word"."BookReadings" ("Id") ON DELETE CASCADE,
    CONSTRAINT "BookReadingEntries_Pages_CK" CHECK ("FromPage" >= 1 AND "ToPage" >= "FromPage" AND "ToPage" <= 10000)
);

CREATE INDEX IF NOT EXISTS "BookReadingEntries_ReadingId_idx" ON "unshackled-word"."BookReadingEntries" ("ReadingId");

CREATE TABLE IF NOT EXISTS "unshackled-word"."StudyGoals"
(
    "Id"        int4         GENERATED ALWAYS AS IDENTITY,
    "UserId"    int4         NOT NULL,
    "Name"      varchar(120) NOT NULL,
    "DueDate"   date         NOT NULL,
    "State"     varchar(9)   NOT NULL DEFAULT 'open',
    "CreatedAt" timestamptz  NOT NULL DEFAULT now(),
    CONSTRAINT "StudyGoals_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "StudyGoals_Users_FK" FOREIGN KEY ("UserId") REFERENCES "unshackled-word"."Users" ("Id"),
    CONSTRAINT "StudyGoals_Name_CK" CHECK (char_length(btrim("Name")) > 0),
    CONSTRAINT "StudyGoals_State_CK" CHECK ("State" IN ('open', 'finished', 'abandoned'))
);

CREATE INDEX IF NOT EXISTS "StudyGoals_UserId_idx" ON "unshackled-word"."StudyGoals" ("UserId");

CREATE TABLE IF NOT EXISTS "unshackled-word"."StudyGoalReadings"
(
    "GoalId"    int4 NOT NULL,
    "ReadingId" int4 NOT NULL,
    CONSTRAINT "StudyGoalReadings_PK" PRIMARY KEY ("GoalId", "ReadingId"),
    CONSTRAINT "StudyGoalReadings_StudyGoals_FK" FOREIGN KEY ("GoalId") REFERENCES "unshackled-word"."StudyGoals" ("Id") ON DELETE CASCADE,
    CONSTRAINT "StudyGoalReadings_BookReadings_FK" FOREIGN KEY ("ReadingId") REFERENCES "unshackled-word"."BookReadings" ("Id") ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS "StudyGoalReadings_ReadingId_idx" ON "unshackled-word"."StudyGoalReadings" ("ReadingId");

COMMENT ON TABLE "unshackled-word"."LibraryAuthors" IS 'Authors of the shared book library (roadmap 0047, CC0). Note tells people of the same name apart, e.g. "1703–1758".';
COMMENT ON TABLE "unshackled-word"."LibraryPublishers" IS 'Publishers of the shared book library (roadmap 0047, CC0).';
COMMENT ON TABLE "unshackled-word"."LibraryBooks" IS 'Shared book library (roadmap 0047, CC0), one row per edition. Changed by its creator and by maintainers; a book somebody reads cannot be deleted.';
COMMENT ON TABLE "unshackled-word"."LibraryBookAuthors" IS 'Authors of a library book, ordered by Position; an author in use cannot be deleted.';
COMMENT ON TABLE "unshackled-word"."LibraryBookIsbns" IS 'ISBNs of a library book as 13 digits; an ISBN belongs to one book.';
COMMENT ON TABLE "unshackled-word"."BookReadings" IS 'A user reads a library book (roadmap 0047), private to the user. At most one open reading per user and book. State finished means marked as read: all pages count as read, whatever was recorded.';
COMMENT ON COLUMN "unshackled-word"."BookReadings"."FromPage" IS 'First page to read, copied from the book at the start, so later corrections of the book do not change the numbers of the reader.';
COMMENT ON COLUMN "unshackled-word"."BookReadings"."ToPage" IS 'Last page to read, copied like FromPage.';
COMMENT ON TABLE "unshackled-word"."BookReadingEntries" IS 'Page ranges read; they may overlap, the numbers are calculated from them and never stored.';
COMMENT ON COLUMN "unshackled-word"."BookReadingEntries"."ReadOn" IS 'Day of reading; null: read before tracking, counts as read but not for the speed.';
COMMENT ON TABLE "unshackled-word"."StudyGoals" IS 'Study goal of a user (roadmap 0047): several readings with one due date, private to the user.';
COMMENT ON TABLE "unshackled-word"."StudyGoalReadings" IS 'Readings of a study goal; goal and reading belong to the same user, which the service checks.';

ALTER TABLE "unshackled-word"."AdminLog" DROP CONSTRAINT IF EXISTS "AdminLog_Action_CK";

ALTER TABLE "unshackled-word"."AdminLog"
    ADD CONSTRAINT "AdminLog_Action_CK" CHECK ("Action" IN (
        'user_created', 'user_updated', 'role_granted', 'role_revoked', 'user_deactivated', 'user_reactivated',
        'password_reset_sent', 'welcome_sent', 'invite_created', 'invite_revoked', 'invite_emailed',
        'note_approved', 'note_rejected', 'note_hidden', 'note_unhidden',
        'tsk_proposal_accepted', 'tsk_proposal_rejected',
        'ai_key_set', 'ai_key_removed', 'ai_keys_rewrapped',
        'app_setting_changed',
        'lemma_form_added', 'lemma_form_updated', 'lemma_form_removed',
        'print_layout_created', 'print_layout_updated', 'print_layout_deleted',
        'print_layout_accepted', 'print_layout_rejected', 'print_layout_proposal_accepted', 'print_layout_proposal_rejected',
        'speaker_proposal_accepted', 'speaker_proposal_rejected',
        'color_layer_hidden', 'color_layer_unhidden',
        'library_entry_updated', 'library_entry_deleted', 'library_entry_merged'
    ));
