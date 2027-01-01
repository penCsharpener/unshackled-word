# 0047 · File of a user's own data

Draft: view "Export und Import" in [click-dummy-notes.html](click-dummy-notes.html). Page `/books/transfer`, laid out like the tab in [08-library-file.md](08-library-file.md).

## Format

`my-books-YYYYMMDD-HHmmss.json`, format `unshackled-word.my-books`, version 1, same head as the library file:

```json
{
  "books": [{ "key": 1, "title": "…", "isbns": ["9780000000002"] }],
  "readings": [{
    "key": 1, "book": 1, "fromPage": 1, "toPage": 300, "dueDate": "2027-01-16",
    "state": "open", "closedOn": null, "createdAt": "…",
    "entries": [{ "readOn": "2027-01-04", "fromPage": 1, "toPage": 20 }]
  }],
  "goals": [{ "name": "Prüfung Dogmatik", "dueDate": "2027-02-15", "state": "open", "createdAt": "…", "readings": [1] }],
  "notes": [{ "id": "8f0c…", "book": 1, "fromPage": 34, "toPage": null, "line": 12, "bodyMarkdown": "…", "createdAt": "…", "updatedAt": "…" }]
}
```

- `key` counts inside the file. There are no ids of the installation, no name and no e-mail address; only notes keep their own id. Books carry the full book object.
- Only books with a reading or a note are in it.

## Import

The file is untrusted input: it can come from anywhere and be edited by hand. Checks come before the lock, then everything runs in one transaction with the lock of the library import.

| Part | Rule |
|---|---|
| File | at most 20 MB, 1,000 books, 2,000 readings, 50,000 entries, 200 goals, 10,000 notes; unknown format or version refused with a code (`fileTooLarge`, `tooManyBooks`, `tooManyReadings`, `tooManyEntries`, `tooManyGoals`, `tooManyNotes`, `fileFormat`, `fileVersion`). The export answers 409 with the same codes when the data is beyond these limits. 400 `preview` or `timeZone` if one of them is missing |
| Books | matched as in [08-library-file.md](08-library-file.md); a match is used, a missing book is added with the user as creator. More than 300 missing books refuse the whole file (`tooManyNewBooks`), otherwise a second import of the same file would add the next 300. A book nothing in the file refers to is ignored. An invalid book is dropped with its readings and notes |
| Readings | dropped if the user had a reading of that book before the import; otherwise all readings of the book are added, but only one open one |
| Entries | added with their reading; an invalid one is left out and counted |
| Goals | dropped if name (ignoring case) and due date exist. Each reading of a goal is the imported one or, if that was dropped, the one here that a new goal would take; this never starts a reading. If none is left the goal is dropped, if some are missing the result says how many |
| Notes | dropped if the id exists for this user; otherwise added to the matched book. The limit per book counts the notes here |

**Checks per row** are those of the normal endpoints (`LibraryRules`, `StudyGoalRules`, the limits of a note), including "not in the future" for reading days and `closedOn` in the user's time zone. Two differences, because such data exists rightly: a reading may reach beyond the pages of the library book (it was corrected later), and an entry beyond the pages of its reading (the range was narrowed later). `closedOn` is required exactly when the reading is not open; `createdAt` and `updatedAt` are cut to now.

Result: numbers per part, titles of the books added to the library, and everything dropped with its reason (`readingExists`, `secondOpenReading`, `goalExists`, `goalWithoutBooks`, `noteExists`, `noteDiffers`, `bookInvalid`, `invalid`).

## Page

- **Export:** says what the file contains and that it holds private notes in plain text.
- **Import:** file, preview, result. The preview names the books that will be added to the library and says that all signed-in users see them, without the user's name.
- The link "Export und Import" stands at the end of "Meine Bücher", also in its empty state: after a move, that is where a user starts.
- Afterwards the caches of readings, goals, notes and library are dropped (`refreshReadings`, `refreshLibrary`).
