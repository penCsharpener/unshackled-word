# 0047 · Goal

The app tracks reading in the Bible (roadmap 0038) and vocabulary cards (0022), but not the books somebody reads for their theological studies. Whoever has to finish three books before an exam works out the pages per day by hand.

End state:

- **Shared library:** signed-in users add books with title, authors, publisher, ISBNs, page numbers and a short description. Authors and publishers are picked from a searchable dropdown; a missing one is added on the spot.
- **My books:** a user starts a book from the library and records the page ranges they read. The app shows the share read, the average speed (per calendar day or per reading day) and when the book will be finished at that speed.
- **Due date:** with a target date the app shows how many pages are due each day, and today's share of it.
- **Study goals:** a goal has a due date and several books, and shows the same numbers over all of them.
- **Notes:** a user writes Markdown notes on a book with a page and a line, and downloads them as one `.md` file per book.
- **Moving data:** admins move a library between installations as a file; every user takes their own readings, goals and notes along the same way.
- **Dashboard:** `/bible` shows the books in progress and the next study goal.

## Out of scope

- Book covers.
- Looking up book data by ISBN at an outside service.
- Reading time in minutes, pages per hour.
- A fixed reading order or a planned date per book inside a goal.
- Ratings, lending, e-book positions in percent.
- Seeing or comparing the progress of other users, reminders.
- The library in the seed or in git. It stays data of the installation and moves only as a file.
- Sharing notes on books, a search over them, importing an edited `.md` file.
