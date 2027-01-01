# 0047 · Assumptions for notes and files

Made while planning, open to veto in the review of the draft. What the maintainer decided is in [02-decisions.md](02-decisions.md).

| Assumption | Row |
|---|---|
| A note may have no page: then it is about the whole book and stands first. A line needs a page and belongs to the first page of a range | 0047.13 |
| A page outside the book or outside "Meine Seiten" is a hint, not an error: the page numbers in the library can be wrong, and a preface can be worth a note | 0047.13 |
| A book with notes of anybody cannot be deleted, as with readings; the message does not say whose notes they are | 0047.13 |
| At most 20,000 characters per note (as for Bible notes) and 500 notes per user and book | 0047.13 |
| Books with own notes but without a reading stand in a group "Nur Notizen" under "Meine Bücher", otherwise nobody would find them again | 0047.13f2 |
| The `.md` file is for reading and passing on; only the data file can be imported again | 0047.14 |
| Only admins export and import the library. Maintainers correct single books, which can be undone by hand; an import writes thousands at once | 0047.15 |
| The importing admin becomes the creator of the imported books. Who created them elsewhere is not in the file, so the former creators cannot edit them here | 0047.16 |
| A dropped book is dropped completely: its other ISBNs are not added to the existing book | 0047.16 |
| The notes travel in the user's data file | 0047.17 |
| A note that exists here is kept, also when the one in the file is newer; if the texts differ, the result says so | 0047.18 |
| If any reading of a book exists here, whatever its state, all readings of that book in the file are dropped | 0047.18 |
| A goal with the same name and due date is kept. A new goal takes the reading that exists here when the imported one was dropped | 0047.18 |
| A user's file can add at most 300 books to the shared library | 0047.18 |
| Nothing is written before a preview, and an import has no "undo" | 0047.16, 0047.18 |

## Findings in the code

- **Bible notes (roadmap 0023) bring most of it:** `NoteEditor` and `NoteView` (MDXEditor, no HTML, links with unknown schemes become text), `noteExcerpt` for lists, and `NoteBodyLinker`, which turns "Röm 8,28" into a link to the reader. Their table does not fit: it is built around Bible passages, visibility and review.
- **An editor per list row is too heavy.** `NoteView` is an MDXEditor in read-only mode; `MyNotesPage` therefore shows plain excerpts.
- **Two kinds of import exist.** `/edit/imports` reads files from `temp/` on the server, which needs access to the machine. The audio upload takes a file from the browser. Moving a library between installations needs the second kind.
- **nginx accepts 50 MB** (`deployment/nginx.prod.conf`), the ASP.NET default is about 28 MB. The limits below stay under both.
- **`DeleteBookAsync` already answers "in use" for any foreign key violation;** merging books does not expect one.
- **Signed-in users are never rate-limited** (roadmap 0015). Imports are limited by size and count instead.
