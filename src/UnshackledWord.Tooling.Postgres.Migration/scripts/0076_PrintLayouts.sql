-- Printed editions (roadmap 0040.8, docs/roadmaps/0040-book-view/04-print-editions.md). We record where the pages of a printed Bible begin, never its text.
--   PrintLayouts          one printed edition
--   PrintLayoutIsbns      ISBNs of an edition, always 13 digits; an ISBN belongs to one edition
--   PrintLayoutPages      one row per recorded page
--   PrintLayoutColumns    first word of a column
--   PrintLayoutBreaks     new paragraph before a word
--   PrintLayoutProposals  suggested state of one page (the pattern of "TskCurationProposals", migration 0046)
--   PrintLayoutAudit      append-only history of applied page changes, local data like "TskCurationAudit"
-- Words are keyed like notes and TSK links by ("HebRefId", position in the Elb1871 verse) plus the quoted word; "HebRefId" has no foreign key on
-- purpose: an import may rebuild Elb1871Verses and must not delete recorded pages.
-- Deleting an edition removes its ISBNs, pages, columns, breaks and proposals; the audit rows stay (no foreign key on "PrintLayoutId").
-- No ON DELETE CASCADE on "Users": users are deactivated, not deleted (roadmap 0020).
-- Creating, changing and deleting an edition by a maintainer writes the admin log: extend "AdminLog_Action_CK" (migrations 0035, 0043, 0046, 0060,
-- 0066, 0068) by print_layout_created, print_layout_updated, print_layout_deleted ("Details" = { printLayoutId, before, after }).
--
-- Idempotent: safe to run again.

CREATE TABLE IF NOT EXISTS "unshackled-word"."PrintLayouts"
(
    "Id"                 int4         GENERATED ALWAYS AS IDENTITY,
    "Name"               varchar(120) NOT NULL,
    "FirstPage"          int4         NOT NULL,
    "LastPage"           int4         NOT NULL,
    "ColumnsPerPage"     int2         NOT NULL,
    "LinesPerColumn"     int2         NOT NULL,
    "ColumnWidthEm"      numeric(4,1) NOT NULL,
    "VersePerLine"       bool         NOT NULL DEFAULT false,
    "BookStart"          varchar(11)  NOT NULL DEFAULT 'continuous',
    "EvenPagesLeft"      bool         NOT NULL DEFAULT true,
    "OpenEstimatedPages" bool         NOT NULL DEFAULT false,
    "State"              varchar(8)   NOT NULL DEFAULT 'proposed',
    "CreatedByUserId"    int4         NULL,
    "UpdatedAt"          timestamptz  NOT NULL DEFAULT now(),
    CONSTRAINT "PrintLayouts_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "PrintLayouts_CreatedBy_FK" FOREIGN KEY ("CreatedByUserId") REFERENCES "unshackled-word"."Users" ("Id"),
    CONSTRAINT "PrintLayouts_Name_CK" CHECK (char_length(btrim("Name")) > 0),
    CONSTRAINT "PrintLayouts_Pages_CK" CHECK ("FirstPage" >= 1 AND "LastPage" >= "FirstPage" AND "LastPage" <= 10000),
    CONSTRAINT "PrintLayouts_ColumnsPerPage_CK" CHECK ("ColumnsPerPage" IN (1, 2)),
    CONSTRAINT "PrintLayouts_LinesPerColumn_CK" CHECK ("LinesPerColumn" BETWEEN 30 AND 70),
    CONSTRAINT "PrintLayouts_ColumnWidthEm_CK" CHECK ("ColumnWidthEm" BETWEEN 16 AND 44),
    CONSTRAINT "PrintLayouts_BookStart_CK" CHECK ("BookStart" IN ('continuous', 'newPage', 'newLeftPage')),
    CONSTRAINT "PrintLayouts_State_CK" CHECK ("State" IN ('proposed', 'active', 'rejected'))
);

-- the own proposed editions of a user
CREATE INDEX IF NOT EXISTS "PrintLayouts_CreatedBy_idx" ON "unshackled-word"."PrintLayouts" ("CreatedByUserId");

CREATE TABLE IF NOT EXISTS "unshackled-word"."PrintLayoutIsbns"
(
    "Isbn13"        char(13) NOT NULL,
    "PrintLayoutId" int4     NOT NULL,
    CONSTRAINT "PrintLayoutIsbns_PK" PRIMARY KEY ("Isbn13"),
    CONSTRAINT "PrintLayoutIsbns_PrintLayouts_FK" FOREIGN KEY ("PrintLayoutId") REFERENCES "unshackled-word"."PrintLayouts" ("Id") ON DELETE CASCADE,
    CONSTRAINT "PrintLayoutIsbns_Isbn13_CK" CHECK ("Isbn13" ~ '^97[89][0-9]{10}$')
);

CREATE INDEX IF NOT EXISTS "PrintLayoutIsbns_PrintLayout_idx" ON "unshackled-word"."PrintLayoutIsbns" ("PrintLayoutId");

CREATE TABLE IF NOT EXISTS "unshackled-word"."PrintLayoutPages"
(
    "PrintLayoutId"   int4        NOT NULL,
    "Page"            int4        NOT NULL,
    "LineCount"       int2        NULL,
    "UpdatedAt"       timestamptz NOT NULL DEFAULT now(),
    "UpdatedByUserId" int4        NULL,
    CONSTRAINT "PrintLayoutPages_PK" PRIMARY KEY ("PrintLayoutId", "Page"),
    CONSTRAINT "PrintLayoutPages_PrintLayouts_FK" FOREIGN KEY ("PrintLayoutId") REFERENCES "unshackled-word"."PrintLayouts" ("Id") ON DELETE CASCADE,
    CONSTRAINT "PrintLayoutPages_UpdatedBy_FK" FOREIGN KEY ("UpdatedByUserId") REFERENCES "unshackled-word"."Users" ("Id"),
    CONSTRAINT "PrintLayoutPages_Page_CK" CHECK ("Page" >= 1),
    CONSTRAINT "PrintLayoutPages_LineCount_CK" CHECK ("LineCount" IS NULL OR "LineCount" BETWEEN 1 AND 70)
);

CREATE TABLE IF NOT EXISTS "unshackled-word"."PrintLayoutColumns"
(
    "PrintLayoutId" int4         NOT NULL,
    "Page"          int4         NOT NULL,
    "Column"        int2         NOT NULL,
    "StartHebRefId" int4         NOT NULL,
    "StartPosition" int4         NOT NULL,
    "QuotedWord"    varchar(100) NOT NULL,
    CONSTRAINT "PrintLayoutColumns_PK" PRIMARY KEY ("PrintLayoutId", "Page", "Column"),
    CONSTRAINT "PrintLayoutColumns_PrintLayouts_FK" FOREIGN KEY ("PrintLayoutId") REFERENCES "unshackled-word"."PrintLayouts" ("Id") ON DELETE CASCADE,
    -- two columns never start at the same word; deferrable so that one save can move several starts
    CONSTRAINT "PrintLayoutColumns_Start_UQ" UNIQUE ("PrintLayoutId", "StartHebRefId", "StartPosition") DEFERRABLE INITIALLY IMMEDIATE,
    CONSTRAINT "PrintLayoutColumns_Page_CK" CHECK ("Page" >= 1),
    CONSTRAINT "PrintLayoutColumns_Column_CK" CHECK ("Column" IN (1, 2)),
    CONSTRAINT "PrintLayoutColumns_Position_CK" CHECK ("StartPosition" >= 1)
);

CREATE TABLE IF NOT EXISTS "unshackled-word"."PrintLayoutBreaks"
(
    "PrintLayoutId"    int4         NOT NULL,
    "HebRefId"         int4         NOT NULL,
    "Position"         int4         NOT NULL,
    "EmptyLinesBefore" int2         NOT NULL DEFAULT 0,
    "QuotedWord"       varchar(100) NOT NULL,
    CONSTRAINT "PrintLayoutBreaks_PK" PRIMARY KEY ("PrintLayoutId", "HebRefId", "Position"),
    CONSTRAINT "PrintLayoutBreaks_PrintLayouts_FK" FOREIGN KEY ("PrintLayoutId") REFERENCES "unshackled-word"."PrintLayouts" ("Id") ON DELETE CASCADE,
    CONSTRAINT "PrintLayoutBreaks_Position_CK" CHECK ("Position" >= 1),
    CONSTRAINT "PrintLayoutBreaks_EmptyLines_CK" CHECK ("EmptyLinesBefore" BETWEEN 0 AND 6)
);

CREATE TABLE IF NOT EXISTS "unshackled-word"."PrintLayoutProposals"
(
    "Id"              int4         GENERATED ALWAYS AS IDENTITY,
    "PrintLayoutId"   int4         NOT NULL,
    "Page"            int4         NOT NULL,
    "Desired"         jsonb        NOT NULL,
    "BaseUpdatedAt"   timestamptz  NULL,
    "UserId"          int4         NOT NULL,
    "CreatedAt"       timestamptz  NOT NULL DEFAULT now(),
    "State"           varchar(10)  NOT NULL DEFAULT 'pending',
    "DecidedByUserId" int4         NULL,
    "DecidedAt"       timestamptz  NULL,
    "Reason"          varchar(500) NULL,
    CONSTRAINT "PrintLayoutProposals_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "PrintLayoutProposals_PrintLayouts_FK" FOREIGN KEY ("PrintLayoutId") REFERENCES "unshackled-word"."PrintLayouts" ("Id") ON DELETE CASCADE,
    CONSTRAINT "PrintLayoutProposals_User_FK" FOREIGN KEY ("UserId") REFERENCES "unshackled-word"."Users" ("Id"),
    CONSTRAINT "PrintLayoutProposals_DecidedBy_FK" FOREIGN KEY ("DecidedByUserId") REFERENCES "unshackled-word"."Users" ("Id"),
    CONSTRAINT "PrintLayoutProposals_Page_CK" CHECK ("Page" >= 1),
    CONSTRAINT "PrintLayoutProposals_State_CK" CHECK ("State" IN ('pending', 'accepted', 'rejected', 'superseded')),
    CONSTRAINT "PrintLayoutProposals_Decided_CK" CHECK (("State" = 'pending') = ("DecidedAt" IS NULL)),
    CONSTRAINT "PrintLayoutProposals_Reason_CK" CHECK ("Reason" IS NULL OR char_length(btrim("Reason")) > 0)
);

-- one pending proposal per user, edition and page
CREATE UNIQUE INDEX IF NOT EXISTS "PrintLayoutProposals_Pending_UX" ON "unshackled-word"."PrintLayoutProposals"
    ("UserId", "PrintLayoutId", "Page")
    WHERE "State" = 'pending';

-- the review list and the pending proposals of one page
CREATE INDEX IF NOT EXISTS "PrintLayoutProposals_PendingPage_idx" ON "unshackled-word"."PrintLayoutProposals"
    ("PrintLayoutId", "Page", "CreatedAt")
    WHERE "State" = 'pending';

-- the own list of a user, newest first
CREATE INDEX IF NOT EXISTS "PrintLayoutProposals_User_idx" ON "unshackled-word"."PrintLayoutProposals" ("UserId", "CreatedAt" DESC);

CREATE TABLE IF NOT EXISTS "unshackled-word"."PrintLayoutAudit"
(
    "Id"            int8        GENERATED ALWAYS AS IDENTITY,
    "PrintLayoutId" int4        NOT NULL,
    "Page"          int4        NOT NULL,
    "Before"        jsonb       NULL,
    "After"         jsonb       NULL,
    "UserId"        int4        NULL,
    "At"            timestamptz NOT NULL DEFAULT now(),
    "Source"        varchar(8)  NOT NULL,
    CONSTRAINT "PrintLayoutAudit_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "PrintLayoutAudit_Users_FK" FOREIGN KEY ("UserId") REFERENCES "unshackled-word"."Users" ("Id"),
    CONSTRAINT "PrintLayoutAudit_Source_CK" CHECK ("Source" IN ('edit', 'proposal', 'import'))
);

-- history of one page, newest first
CREATE INDEX IF NOT EXISTS "PrintLayoutAudit_Page_idx" ON "unshackled-word"."PrintLayoutAudit" ("PrintLayoutId", "Page", "At" DESC);

COMMENT ON TABLE "unshackled-word"."PrintLayouts" IS 'Printed Bible editions (roadmap 0040): page range, column shape and settings of one edition.';
COMMENT ON COLUMN "unshackled-word"."PrintLayouts"."FirstPage" IS 'Page of Genesis 1:1.';
COMMENT ON COLUMN "unshackled-word"."PrintLayouts"."LastPage" IS 'Page of Revelation 22:21.';
COMMENT ON COLUMN "unshackled-word"."PrintLayouts"."BookStart" IS 'continuous (text runs on) | newPage | newLeftPage: where a Bible book starts.';
COMMENT ON COLUMN "unshackled-word"."PrintLayouts"."State" IS 'proposed (seen by its author and maintainers) | active (public) | rejected.';
COMMENT ON COLUMN "unshackled-word"."PrintLayouts"."CreatedByUserId" IS 'Author; NULL after a seed import.';
COMMENT ON TABLE "unshackled-word"."PrintLayoutPages" IS 'Recorded pages of an edition. "LineCount" only for a page that ends early.';
COMMENT ON TABLE "unshackled-word"."PrintLayoutColumns" IS 'First word of a column of a printed page (Elb1871 verse and word position).';
COMMENT ON TABLE "unshackled-word"."PrintLayoutBreaks" IS 'New paragraph before a word, with 0 to 6 empty lines.';
COMMENT ON TABLE "unshackled-word"."PrintLayoutProposals" IS 'Suggested state of one page by non-maintainers. Local data, not part of the repo seed.';
COMMENT ON TABLE "unshackled-word"."PrintLayoutAudit" IS 'Append-only history of page changes. Local data, not part of the repo seed.';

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
        'print_layout_created', 'print_layout_updated', 'print_layout_deleted'
    ));
