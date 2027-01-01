# 0047 · Data model

Tables of the library and the readings: migration `0092_BookLibrary.sql`, schema `unshackled-word`, style of 0091. Only new tables; no existing data is touched except the `AdminLog_Action_CK` check (last changed in 0089). The prefix `Library` keeps them apart from the books of the Bible.

```
LibraryPublishers 1 ── n LibraryBooks n ── n LibraryAuthors   (LibraryBookAuthors)
                          │ 1 ── n LibraryBookIsbns
                          │
                          1 ── n BookReadings 1 ── n BookReadingEntries
                                     n ── n StudyGoals        (StudyGoalReadings)
```

| Table | Columns | Rules |
|---|---|---|
| `LibraryAuthors` | `Id`, `LastName` varchar(100), `FirstName` varchar(100) null, `Note` varchar(60) null, `CreatedByUserId` | unique index on `lower` of the three, null as empty text |
| `LibraryPublishers` | `Id`, `Name` varchar(120), `Place` varchar(80) null, `CreatedByUserId` | unique index on `lower("Name")` |
| `LibraryBooks` | `Id`, `Title`, `Subtitle`, `PublisherId` null, `FirstPage`, `LastPage`, `Year` null, `Edition` null, `Description` null, `CreatedByUserId`, `CreatedAt`, `UpdatedAt` | 1 ≤ first ≤ last ≤ 10000 |
| `LibraryBookAuthors` | `BookId`, `AuthorId`, `Position` | key (`BookId`, `AuthorId`); cascade from the book, not from the author |
| `LibraryBookIsbns` | `Isbn13` char(13), `BookId` | key `Isbn13`, so an ISBN belongs to one book; same check as `PrintLayoutIsbns` |
| `BookReadings` | `Id`, `UserId`, `BookId`, `FromPage`, `ToPage`, `DueDate` null, `State` (`open`, `finished`, `abandoned`), `ClosedOn` null, `CreatedAt` | at most one `open` per user and book (partial unique index); a book can be read again. `finished` is "als gelesen markiert"; a book marked without starting gets a row in this state with no entries |
| `BookReadingEntries` | `Id`, `ReadingId`, `ReadOn` date null, `FromPage`, `ToPage`, `CreatedAt` | `ReadOn` null means "vorher gelesen"; cascade from the reading |
| `StudyGoals` | `Id`, `UserId`, `Name` varchar(120), `DueDate`, `State` (`open`, `finished`, `abandoned`), `CreatedAt` | due date is required |
| `StudyGoalReadings` | `GoalId`, `ReadingId` | both of the same user, checked in the service; cascade from both sides |

- **Foreign keys without cascade** from `BookReadings` to `LibraryBooks`, and from books to authors and publishers: an entry in use cannot be deleted, not even by mistake.
- **Calculated numbers are not stored.** They come from the entries each time; a user has at most a few hundred.
- **A goal points to readings, not to books,** so reading a book again does not change a goal that holds the earlier reading. Adding a book takes the user's open reading; without one the latest reading if it is finished (the book counts as read); otherwise a new reading is created.
- **Entries may overlap.** What counts is decided in [05-progress-and-forecast.md](05-progress-and-forecast.md), not by a constraint.

## Merging

- Authors, publishers: point all books to the remaining entry, delete the other. If a book names both authors, the row that would double is dropped.
- Books: move readings and ISBNs, delete the other. Readings keep their own page range. Refused if the page ranges of the two books differ (then they are different editions) or if a user has an open reading of both.
- Every merge runs in one transaction and writes the admin log with the deleted entry and the moved ids.

## Notes on books

Migration `0093_BookNotes.sql` (0092 is the highest number today; check again before writing), idempotent like 0092. It also adds `library_imported` to `AdminLog_Action_CK`, with the whole list of 0092 repeated.

```sql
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
```

- **User and book, not the reading.** Reading again, giving up or removing the book from "Meine Bücher" never touches a note.
- **The key contains the user.** The uuid travels in the user's file and recognises a note on the next import. With the uuid alone as key, a file imported into a second account of the same installation would collide with the notes of the first one.
- **No cascade from the book.** A book with notes counts as in use. The check in `DeleteBookAsync` asks for notes too; the foreign key catches a note written in between.
- **Merging books** moves the notes with the readings and writes their ids to the admin log, never their text. Merging needs equal page ranges, so the page references stay right. This has to land with the migration: without it, merging a book with notes fails at the foreign key.
- **Lock order as before:** writing a new note takes the table `LibraryBooks` (`ROW SHARE`) first.
