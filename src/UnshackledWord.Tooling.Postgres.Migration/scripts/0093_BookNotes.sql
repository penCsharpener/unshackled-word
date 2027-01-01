-- Notes on library books (roadmap 0047.13, docs/roadmaps/0047-book-library/04-data-model.md).
--   BookNotes   Markdown note of one user on a book, with an optional page, page range and line
-- The note hangs on user and book, not on a reading: reading again or giving up never touches it.
-- The key contains the user, because the uuid travels in the file of the own data and two accounts can import the same file.
-- No ON DELETE CASCADE from "LibraryBooks": a book with notes is in use and cannot be deleted. None on "Users" either, as in 0092.
-- Extends "AdminLog_Action_CK" (0092) by library_imported.
--
-- Idempotent: safe to run again.

CREATE TABLE IF NOT EXISTS "unshackled-word"."BookNotes"
(
    "Id"           uuid        NOT NULL DEFAULT gen_random_uuid(),
    "UserId"       int4        NOT NULL,
    "BookId"       int4        NOT NULL,
    "FromPage"     int4        NULL,
    "ToPage"       int4        NULL,
    "Line"         int2        NULL,
    "BodyMarkdown" text        NOT NULL,
    "CreatedAt"    timestamptz NOT NULL DEFAULT now(),
    "UpdatedAt"    timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT "BookNotes_PK" PRIMARY KEY ("UserId", "Id"),
    CONSTRAINT "BookNotes_Users_FK" FOREIGN KEY ("UserId") REFERENCES "unshackled-word"."Users" ("Id"),
    CONSTRAINT "BookNotes_LibraryBooks_FK" FOREIGN KEY ("BookId") REFERENCES "unshackled-word"."LibraryBooks" ("Id"),
    CONSTRAINT "BookNotes_Page_CK" CHECK (
           ("FromPage" IS NULL AND "ToPage" IS NULL AND "Line" IS NULL)
        OR ("FromPage" IS NOT NULL AND "FromPage" BETWEEN 1 AND 10000)),
    CONSTRAINT "BookNotes_ToPage_CK" CHECK ("ToPage" IS NULL OR ("ToPage" > "FromPage" AND "ToPage" <= 10000)),
    CONSTRAINT "BookNotes_Line_CK" CHECK ("Line" IS NULL OR "Line" BETWEEN 1 AND 200),
    CONSTRAINT "BookNotes_Body_CK" CHECK (char_length("BodyMarkdown") BETWEEN 1 AND 20000)
);

CREATE INDEX IF NOT EXISTS "BookNotes_UserId_BookId_idx" ON "unshackled-word"."BookNotes" ("UserId", "BookId");

CREATE INDEX IF NOT EXISTS "BookNotes_BookId_idx" ON "unshackled-word"."BookNotes" ("BookId");

COMMENT ON TABLE "unshackled-word"."BookNotes" IS 'Note of a user on a library book (roadmap 0047), private to its author, also towards maintainers. At most 500 per user and book when written; a merge of books may exceed it.';
COMMENT ON COLUMN "unshackled-word"."BookNotes"."FromPage" IS 'Page of the note; null: about the whole book. May lie outside the pages of the book.';
COMMENT ON COLUMN "unshackled-word"."BookNotes"."ToPage" IS 'Last page of a range, null for a single page.';
COMMENT ON COLUMN "unshackled-word"."BookNotes"."Line" IS 'Line on FromPage.';
COMMENT ON COLUMN "unshackled-word"."BookNotes"."UpdatedAt" IS 'Last change by the author, grows with every change; an edit names the value it started from. Not touched by a merge of books.';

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
        'library_entry_updated', 'library_entry_deleted', 'library_entry_merged', 'library_imported'
    ));
