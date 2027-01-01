# 0047 · Data model

Migration `0092_BookLibrary.sql`, schema `unshackled-word`, style of 0091. Only new tables; no existing data is touched except the `AdminLog_Action_CK` check (last changed in 0089). The prefix `Library` keeps them apart from the books of the Bible.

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
