# 0047 · Decisions

## Confirmed by the maintainer (2027-01-01)

- Progress is recorded as **page ranges** ("120 to 143"), so chapters can be skipped and read out of order.
- A library entry is changed by **its creator and by maintainers**; maintainers also merge duplicates. An entry in use cannot be deleted.
- A study goal counts the **combined pages** of its books, in any order.
- The library is for **signed-in users only**.
- The draft [click-dummy-reading.html](click-dummy-reading.html) is approved with two changes:
  - A book **already read counts as read** when it is added to a goal. "Nochmal lesen" on the book page starts a new reading at zero.
  - A goal can be **finished, given up, reopened and deleted**; only deleting asks for confirmation. None of this changes the readings of its books.
- The form shows **everything on one page**, in the three sections ISBN, book, pages.
- The new component `CreatablePicker` is approved.
- A book can be **marked as read**: it then stands at 100 % with all pages read, whatever was recorded.
- Every signed-in user may add authors and publishers. No covers for now.

Notes and moving data, decided the same day after the first part was built:

- Everything new has to be as **usable on a phone** as the pages from 0047.11f.
- **Notes on books** are seen by their author only: no review, no publishing. They name a page and a line, are Markdown and can be downloaded per book.
- **Admins move a library** as a file. The ISBN is the key: a book whose ISBN exists is dropped. Books without any ISBN are compared by title, authors and number of pages; the same book is dropped, otherwise added. Importing a file twice creates no duplicates.
- **Users export and import** their own goals and progress. If a reading of the book exists here, it is kept and the imported one is dropped and listed.
- A book in a user's file that is missing here is **added to the shared library**, with the user as its creator.

## Plan assumptions (change them in the review of the draft)

Those for notes and moving data are in [02a-assumptions-notes-and-files.md](02a-assumptions-notes-and-files.md).

| Assumption | Row |
|---|---|
| One library entry is one edition: other page numbers are another entry | 0047.1 |
| Subtitle, year and edition are added as optional fields, to tell editions apart | 0047.1 |
| At least one author; publisher and ISBN are optional (old books have neither) | 0047.2 |
| Authors have last name, first name and an optional note ("1703–1758") for people of the same name | 0047.1 |
| A reader can narrow the pages to read, for example without the index; default is the whole book | 0047.4 |
| A reader's page range is copied when they start, so later corrections in the library never change their numbers | 0047.4 |
| Pages read before tracking are entered with a tick "Vorher gelesen": they count as read, not for the speed | 0047.5 |
| Marking as read stores no page ranges: the added pages do not count for the speed, and undoing it brings back the recorded state | 0047.5 |
| A book can be marked as read without starting it first, for books read before using the app | 0047.4 |
| Both speeds are always calculated; the switch "Ausgelassene Tage mitzählen" is on by default and stored per device | 0047.6f |
| A book can belong to several goals | 0047.7 |
| Book pages do not count for the streak on the dashboard, which stays Bible and vocabulary | 0047.8f |

## Findings in the code

- **ISBN handling exists:** `Domain/Models/PrintLayouts/Isbn.cs` normalises to 13 digits and checks the digit, `lib/printLayouts/isbn.ts` mirrors it, and `IsbnFields` is the matching field list. It is page-local to the print editions and has to move to become shared.
- **The dropdown is almost there:** `TextField` with `suggestions` and `SuggestionList` is an accessible combobox, used by `StrongsKeyPicker`. What is missing is the last entry "neu anlegen".
- **`ReadingActivity.Pace` does not fit:** it counts calendar days only, asks for 7 active days and is tied to verses. Books need both speeds and an earlier forecast. Its rules for the Bible stay untouched.
- **Time zones are solved:** the dashboard sends the IANA zone and `PostgresTimeZone` maps outdated names.
- **Users are deactivated, never deleted** (roadmap 0020), so `CreatedByUserId` needs no cascade.
- **Navigation comes from `lib/nav/navItems.ts`:** one entry there shows up in the header menu and on the dashboard.
