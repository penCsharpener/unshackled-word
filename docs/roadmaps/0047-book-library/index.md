# Roadmap 0047: Book library and study goals

Folder roadmap (see the `roadmap-folder` skill): open only the file you need.

| File | Content |
|---|---|
| [01-goal.md](01-goal.md) | What is missing, end state, out of scope |
| [02-decisions.md](02-decisions.md) | Decisions, plan assumptions, findings in the code |
| [02a-assumptions-notes-and-files.md](02a-assumptions-notes-and-files.md) | Assumptions and findings for notes and files |
| [03-forms-and-pages.md](03-forms-and-pages.md) | Book form, pages, dashboard cards, components |
| [04-data-model.md](04-data-model.md) | Tables and rules of migrations 0092 and 0093 |
| [05-progress-and-forecast.md](05-progress-and-forecast.md) | How pages, speed, forecast and daily target are counted |
| [06-api.md](06-api.md) | Endpoints and rights |
| [07-book-notes.md](07-book-notes.md) | Notes on books: reference, page, download |
| [08-library-file.md](08-library-file.md) | Export and import of the library for admins |
| [09-own-data-file.md](09-own-data-file.md) | Export and import of a user's readings, goals and notes |
| [10-tasks.md](10-tasks.md) | Task table |
| [11-risks.md](11-risks.md) | Risks |
| [click-dummy.html](click-dummy.html) | Draft of the form "Buch hinzufügen" in two variants (sample data) |
| [click-dummy-reading.html](click-dummy-reading.html) | Draft of "Meine Bücher", book page with progress, study goals and dashboard cards (sample data) |
| [click-dummy-notes.html](click-dummy-notes.html) | Draft of notes, own export and import, library file (sample data) |

## Status (2027-01-01)

Approved by the maintainer (2027-01-01), including the component `CreatablePicker`. The form is one page with the three sections ISBN, book, pages (variant A of the click dummy). Implementation started.

- 0047.1 done (0.32.0). `Isbn` now lives in `Domain/Models/Publications`. `CreatedByUserId` is required in the library tables. Left to the services: year range, at least one author, entries inside the range of their reading.
- 0047.3f approved (2027-01-01) with two changes, see [02-decisions.md](02-decisions.md).
- 0047.2 done (0.32.1). Added limits: 20 authors and 10 ISBNs per book. The search also finds a partly typed ISBN (4 digits or more). Names that start with the typed text come first in the dropdowns. The own reading in `GET library/books/{id}` comes with 0047.4.
- 0047.2f1 done (0.32.2). Deviations from the click dummy: a known ISBN shows under its own field, Tab leaves a dropdown without choosing, a toast and the book page replace the screen "Buch gespeichert". The tick for "Meine Bücher" comes with 0047.4f.
- 0047.2f2 done (0.32.3). `/books` shows only the library until 0047.4f adds the tabs; the book page shows the book data without progress.
- 0047.4 (backend) done (0.32.4). `PUT` replaces all fields; the page range can only change while the reading is open. Two simultaneous "mark as read" requests can store two finished readings; the page has to block the button while saving.
- 0047.5 and 0047.6 (backend) done (0.32.5, one commit because they share the class `BookProgress`). The numbers sit under `numbers`, with `readingDays` and `noForecast` in addition to [06-api.md](06-api.md); `GET` needs `timeZone`. With one or two reading days the speeds are shown without a date.
- 0047.9 (backend) done (0.32.6). Own endpoints `library/{authors,publishers}/all` list everything in pages for maintainers, and `merge-preview` gives the numbers for the dialog (readings, not distinct readers). A merge may give a book more than 10 ISBNs; the next edit then has to remove some.
- 0047.9f done (0.32.7). The two entries can be swapped in the merge dialog; the admin log shows changed fields of library entries as "old → new".
- 0047.4f and 0047.5f done (0.32.8, one commit because they share files). Deviations from the click dummy: existing progress bars with a small caption; "Rückgängig" stands in the card of the entries; cards under "Meine Bücher" have "Entfernen".
- 0047.7 (backend) done (0.32.9). At most 50 books per goal. A goal that is not open only changes its state (409 `goalClosed`). A goal whose readings were all deleted stays as an empty one and can be changed without a book. After a book merge it can hold two readings of one book; `bookIds` names that book once.
- 0047.6f and 0047.7f done (0.32.10, one commit because both use `NumbersBlock`). `CreatablePicker` has the new prop `sortable`; the goal form switches sorting off. A new due date in the past is refused by the page only. Closed goals show the progress bar without speed and due date.
- 0047.8f done (0.32.11). The two cards appear only once their data is there, so that users without books see no empty frame; for the others the row comes in a moment later and moves the blocks below.
- 0047.10 done (0.32.12), review of the whole roadmap. Fixed: the book picker of the goal form kept own progress in the cache for minutes and across accounts (key with the user id, every write drops it); after editing a book its page briefly offered "Lesen beginnen" although it was being read; "Seiten eintragen" used the day before when the page stayed open past midnight; a goal that starts a book while a maintainer merges books could deadlock; the health check still expected migration 0091. Added the section on books and study goals to the privacy page, and the two entries in `docs/claude`. Kept: all deviations above; in the goal form the preview of pages per day leaves out pages read today in books finished today, the saved goal counts them.
- 0047.11f done (0.32.14). On narrow screens the page form stands first on the book page; "Meine Bücher" has the link "Seiten eintragen", which opens the form with "Bis Seite" focused; targets of 44 px through an optional `touch` prop on `Tabs`, `TextField`, `SuggestionList`, `CreatablePicker`, `IsbnFields` and `Dialog`. Gap: not tested on a real phone keyboard.
- **Extension planned (2027-01-01), draft waiting for approval:** notes on books, file of the library, file of the own data (0047.12f to 0047.19). Nothing of it is implemented. To approve: the click dummy, the [assumptions](02a-assumptions-notes-and-files.md) and the component `FileField`.
- 0047.12f done: the maintainer approved click-dummy-notes.html, the assumptions in 02a and the new component `FileField` on 2027-01-01.
- 0047.13 done (0.32.15). `tooManyNotes` answers 409. A merge moves all notes, also past 500.
- 0047.13f1 and 0047.13f2 done (0.32.16, one commit because they share files). With unsaved text Esc, ✕ and a tap outside ask "Änderungen verwerfen?" like "Abbrechen". The editor is MDXEditor with its source view instead of the "Vorschau" of the dummy. Not yet looked at in a browser at 360 px.
- 0047.14, 0047.15 and 0047.16 (backend) done (0.32.17). Headings in a note are written as stored; an open code block or comment is closed after the note. 5,000 books take 0.5 s to import. Open for the review: the export has no limit, so a library above 5,000 books or 10 MB gives a file that cannot be imported; a request without `preview` writes.
- 0047.14f, 0047.15f and 0047.16f done (0.32.18, one commit because they share `pages/transfer/`). The import lists added books by title only and cannot name the ISBN or the wrong value of a dropped book, because the API does not send them. "Zum Buch" opens a new tab, so that the chosen file stays.
- 0047.17 and 0047.18 (backend) done (0.32.19). Limits of the library file raised to 25 MB and 20,000 books; both exports answer 409 when the data is beyond what an import takes, so a file can always be imported again. A missing `preview` is refused with 400 `preview`. A user file with more than 300 books that are missing here is refused as a whole (`tooManyNewBooks`), otherwise a second import of the same file would add the next 300. 08 and 09 still name the old limits; row 0047.19 corrects them.
- 0047.17f and 0047.18f done (0.32.20, one commit because they share the page). Dropped items stand in four fold-out lists, one entry each, without a link to the book and with "Nr. n in der Datei" for notes, because the answer carries neither book id nor page.
- 0047.19 done (0.32.21), review of 0047.11f to 0047.18f, with the routes called over HTTP and the pages looked at in a browser at 360 px and 1440 px (simulated API). Fixed: a book deleted elsewhere closed an open note dialog and its text was lost; at 360 px the toolbar of the editor covered the first entries of the block type menu and the link form ran out of the screen; the source view was white in dark mode and announced Markdown it cannot format in English only; "5000 Bücher" is now "5.000 Bücher"; a wrong message for an invalid note id. Kept: all deviations above; Esc in an open editor menu also asks about the dialog; the source view of the Bible notes is still white in dark mode. Gap: no real phone and no real phone keyboard.
- 0.32.22, after the review: every button on the book pages is 44 px high on touch screens, and the Markdown source view follows the theme in the Bible notes too, with a visible cursor.
