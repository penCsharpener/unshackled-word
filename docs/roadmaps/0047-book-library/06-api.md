# 0047 · API

Contracts in `Domain.WebApi/Books/`, services in `Application/Features/Books/`, repositories in `Infrastructure/Books/`, endpoints in `Endpoints/Books/`. Every endpoint needs a login (401 without). Readings and goals of somebody else answer 404.

| Endpoint | Purpose |
|---|---|
| `GET api/library/books?query=&page=` | Search title, subtitle, author, publisher, ISBN; 50 per page |
| `GET api/library/books/{id}` | Book with `canEdit` and the own reading |
| `GET api/library/books/by-isbn/{isbn}` | 404 if unknown; for the hint in the form |
| `POST`, `PUT`, `DELETE api/library/books[/{id}]` | 409 for a used ISBN (names the book) or for deleting a book in use |
| `GET`, `POST`, `PUT`, `DELETE api/library/authors[/{id}]` | `GET` takes `query`, at most 20 hits with number of books; 409 if the name exists |
| `GET`, `POST`, `PUT`, `DELETE api/library/publishers[/{id}]` | same |
| `POST api/library/{books,authors,publishers}/{id}/merge` | `{ "intoId": 12 }`, maintainers only |
| `GET api/book-readings?state=&timeZone=` | Own readings with numbers |
| `POST`, `PUT`, `DELETE api/book-readings[/{id}]` | Start, page range, due date, state; `POST` with `"state": "finished"` marks a book as read that was never started, `PUT` marks or reopens (409 if another reading of the book is open) |
| `POST`, `PUT`, `DELETE api/book-readings/{id}/entries[/{entryId}]` | Page range with date; answers with the new numbers |
| `GET`, `POST`, `PUT`, `DELETE api/study-goals[/{id}]` | Goals with numbers (`timeZone` as for readings); `PUT` replaces name, due date, state and the list of books |
| `GET api/book-notes?bookId=` | Own notes on a book in their order, with `bodyMarkdown` and `bodyLinked` |
| `GET api/book-notes/books` | Books with own notes and how many |
| `POST`, `PUT`, `DELETE api/book-notes[/{id}]` | `PUT` replaces reference and text and sends the `updatedAt` it was loaded with; 409 `noteChanged` if the stored one differs |
| `GET api/book-notes/markdown?bookId=&language=` | The `.md` file ([07-book-notes.md](07-book-notes.md)); 404 without notes |
| `GET api/library/export`, `POST api/library/import?preview=` | File of the library ([08-library-file.md](08-library-file.md)) |
| `GET api/my-books/export`, `POST api/my-books/import?preview=&timeZone=` | File of the own data ([09-own-data-file.md](09-own-data-file.md)) |

Both imports take the file as multipart field `file`, like the audio upload, and answer with the same result, as a preview or after writing. Downloads are sent with `Cache-Control: private, no-store`.

Numbers, the same shape for a reading and a goal:

```json
{
  "pagesTotal": 300, "pagesRead": 60, "pagesRemaining": 240,
  "perCalendarDay": { "pages": 15.0, "finishOn": "2027-01-23" },
  "perReadingDay": { "pages": 20.0, "finishOn": "2027-01-19" },
  "due": { "on": "2027-01-16", "pagesPerDay": 25, "today": 10, "overdueDays": 0 }
}
```

## Rights

| Action | Who |
|---|---|
| See the library, add books, authors, publishers | every signed-in user |
| Change or delete an entry | its creator, `Admin`, `Maintainer`; delete only if unused |
| Merge | `Admin`, `Maintainer` |
| Readings, entries, goals, notes on books, file of the own data | only their owner; there is no view for admins |
| Export and import the library | `Admin` |

The check lives in one rule class on the server; the page uses `canEdit`. Changes by a maintainer to the entry of somebody else, and all merges, write the admin log (`library_entry_updated`, `library_entry_deleted`, `library_entry_merged`). An import of the library writes one entry `library_imported`.
