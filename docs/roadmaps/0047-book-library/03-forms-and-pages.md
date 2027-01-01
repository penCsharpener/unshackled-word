# 0047 · Forms and pages

Draft of the form: [click-dummy.html](click-dummy.html). Draft of the other pages: [click-dummy-reading.html](click-dummy-reading.html), approved with the two changes in [02-decisions.md](02-decisions.md), which the file itself does not show.

## Form "Buch hinzufügen"

| Field | Required | Rule |
|---|---|---|
| ISBN (several) | no | ISBN-10 or 13, check digit at the field, stored as 13 digits; an ISBN that exists links to its book and blocks saving |
| Titel | yes | up to 200 characters; similar titles are shown as a hint and do not block |
| Untertitel | no | up to 200 characters |
| Autoren | at least one | searchable dropdown, order can be changed |
| Verlag | no | searchable dropdown |
| Erste, letzte Seite | yes | 1 to 10,000, last not before first; default of the first is 1 |
| Jahr, Auflage | no | year 1400 to next year; edition is free text up to 40 characters |
| Kurzbeschreibung | no | up to 1,000 characters, hint to use one's own words |
| Auch zu „Meine Bücher“ hinzufügen | – | on by default |

**Layout:** one page with three sections (ISBN, book, pages), ISBN first. It is variant A of the click dummy; the edit form is the same component.

**Adding an author or publisher:** the last entry of the dropdown is "„John Newton“ neu anlegen". It opens a small form below the field, filled from what was typed ("John Newton" and "Newton, John" both give last name Newton). The new entry is saved at once and picked. If it exists, the form says so and nothing is saved.

## Pages

| Address | Content |
|---|---|
| `/books` | Tabs "Meine Bücher", "Studienziele", "Bibliothek" (`?tab=`); the library has search over title, author, publisher and ISBN |
| `/books/new`, `/books/:id/edit` | The form |
| `/books/:id` | Book data, description, "Lesen beginnen" and "Als gelesen markieren"; for a started book the progress, numbers, form for a page range, list of entries; own notes ([07-book-notes.md](07-book-notes.md)) |
| `/books/transfer` | Export and import of the own data, linked at the end of "Meine Bücher" ([09-own-data-file.md](09-own-data-file.md)) |
| `/books/goals/new`, `/books/goals/:id/edit` | Name, due date, at least one book |
| `/books/goals/:id` | Goal with due date, its books and the numbers over all; finish, give up, reopen, delete |
| `/edit/library` | Maintainers: authors, publishers and books with number of uses, correct and merge; tab "Übertragen" for admins only ([08-library-file.md](08-library-file.md)) |

**Recording pages:** "Von" is filled with the first unread page after the last entry, so normally only "Bis" is typed. Date defaults to today and can lie in the past, not in the future. Entries can be changed and deleted.

**Marking as read:** "Als gelesen markieren" is always available, also for a book that was never started. The book then shows 100 % and all pages read, the forecast ends, and the recorded ranges stay in the list. "Wieder öffnen" undoes it. When the recorded ranges cover every page the page suggests the button but never presses it alone (as in roadmap 0038). A book can also be given up; that ends the forecast and keeps the pages read so far.

## Dashboard

A row of its own below the three existing cards, absent for users without books:

- **Meine Bücher:** up to three open books, last read first, each with bar, pages read and, with a due date, "heute 12 von 25 Seiten".
- **Studienziel:** the open goal with the nearest due date: bar, pages per day, forecast, and whether that is in time.

## Components

Reused: `TextField`, `SuggestionList`, `Tabs`, `Dialog`, `ProgressBar`, `Switch`, `StatusBadge`, `DashboardCard`, `EmptyState`, `Button`. `IsbnFields` moves to `components/` and is registered.

New, approved: **`CreatablePicker`**, a searchable dropdown over `TextField` and `SuggestionList` for one or several entries, with "neu anlegen" as last entry and a slot for the small form. Used for authors, publishers and for the books of a goal (there without "neu anlegen"). `StrongsKeyPicker` is tied to the lexicon and does not fit.

For notes and files, **waiting for approval**:

- New: **`FileField`**, a button that opens the file dialog of the device, with the name and size of the chosen file, the limit as help text and an error. Used on `/books/transfer` and in the tab "Übertragen". The only file input today sits inside `AudioField` and is tied to recording and playing audio; `TextField` has no file type.
- `ReportList` (a fold-out list with a count) moves from `SeedJobResultView` to `components/`, is registered and takes nodes instead of texts.
- `NoteEditor` gets optional props: a slot for fields above the text, no visibility select, `touch`, no autofocus. `NoteView` gets an optional author.
