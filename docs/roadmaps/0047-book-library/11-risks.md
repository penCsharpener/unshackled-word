# 0047 · Risks worth naming before starting

- **Duplicates are the normal case in a shared library.** ISBN and name checks catch only exact matches; "J. Owen" and "John Owen" both get in. The form therefore asks for the ISBN first and shows similar titles, and merging (0047.9) belongs to this roadmap. Until that row is done, duplicates can only be deleted while unused.
- **Merging cannot be undone.** Afterwards nobody can tell which books named which author. The dialog names the number of books and readers that move, and the admin log keeps the deleted entry with the moved ids, so it can be repaired by hand.
- **Copied blurbs are not free.** Everything created in the app is CC0, but publishers' texts are protected, and a description is visible to all users. The form asks for one's own words and the creator or a maintainer can correct it. Nothing checks it automatically; this is also why the library has no seed export.
- **Correcting page numbers could shift other people's progress.** That is why a reading copies its range at the start. The price: after a real correction readers keep the old end page until they change it; the book page shows when the two differ.
- **A forecast from few days looks more exact than it is.** Three reading days are enough for a date, which can jump by weeks at first. The page says "bei diesem Tempo" and how many reading days it rests on.
- **Two speeds can be misread.** Without skipped days the date is always earlier and flattering for somebody who reads at weekends. Skipped days are therefore counted by default, and both wordings state their condition.
- **What somebody reads can reveal their beliefs.** Readings and goals are visible only to their owner, also not to admins in the app. The library shows who may edit an entry, never who created it or how many read it.
- **Pages without Arabic numbers are not covered.** Roman-numbered prefaces and e-books without pages cannot be recorded. Signal to add it: users enter prefaces as separate books.

For notes and files:

- **The migration and the merge belong together.** With the table in place and the old merge, merging a book with notes fails with a server error. Both are in row 0047.13, which is not to be split.
- **An import cannot be undone in the app.** The preview comes first, the library import is all or nothing, and the admin log names every created id. For the own data there is no such list; books added to the library stay even if the user removes the readings again.
- **Books without ISBN slip through or are dropped wrongly.** "J. Owen" and "John Owen" count as two authors, so the book comes in twice and a maintainer merges it. The other way round, two editions with the same title, authors and number of pages are taken for one; the result names the existing book so that it can be noticed.
- **A user's file writes into the shared library.** Somebody can add 300 made-up books with one file, visible to all. Limits and the normal field checks hold, the creator is stored, but nothing stops a second file. Signal to do more: maintainers start cleaning up after imports.
- **Descriptions move with the library.** Copied blurbs (see above) reach another installation this way. The file is for admins moving their own library, not for publishing.
- **"Keep existing" can keep the older state.** Whoever reads on two installations and imports back and forth does not get the newer entries. The result lists every dropped reading, and notes with a different text are marked. Merging two states is not planned.
- **The own file holds private notes in plain text.** Once downloaded it is outside the app, for example in the download folder of a shared computer. The page says so; the file carries no name or address.
- **An unsaved note is lost when the phone closes the tab.** The dialog guards against Esc and a wrong tap, not against the system. Signal to store drafts on the device: the first user who loses a longer text.
- **MDXEditor on a phone keyboard is untested.** The book pages were only checked at narrow widths in a desktop browser, never on a device (gap of 0047.11f). Toolbar, full-screen dialog and keyboard have to be tried on a real phone in 0047.13f1, before more is built on it.
