# Roadmap 0040: Book view and printed editions

Folder roadmap (see the `roadmap-folder` skill): open only the file you need.

| File | Content |
|---|---|
| [01-goal.md](01-goal.md) | What is missing, end state of both phases, out of scope |
| [02-decisions.md](02-decisions.md) | Decisions, fixed behaviour, findings |
| [03-book-view.md](03-book-view.md) | Phase A: page geometry, line breaking, what is visible, side panels |
| [04-print-editions.md](04-print-editions.md) | Phase B: tables, estimate, editor, page search, endpoints |
| [05-tasks.md](05-tasks.md) | Task tables of both phases |
| [06-risks.md](06-risks.md) | Risks worth naming before starting |
| [click-dummy.html](click-dummy.html) | Draft of all screens, one file, opens in the browser |

## Status (2026-12-25)

In progress. The decisions in [02](02-decisions.md) are confirmed.

- 0040.1f done (0.25.0): between 1024 and 1280 px the reader behaves as on a phone.
- 0040.2 done (0.25.1): the text of a whole Bible book in one answer, checked against `chapterWords` for all 66 books. Revised verses are covered by unit tests only, because the dev database has none.
- 0040.2f done (0.25.2): "Aa" menu, book view with one page and EB Garamond. The address names the first verse that begins on the page, so a page on which chapter 4 starts halfway is still "3" after turning. The footer with the privacy link is hidden in the book view.
- 0040.3f done (0.25.3): two pages, one page or one column; wheel, swipe and keys. Swiping was only simulated, not tried on a real phone.
- 0040.8 done (0.25.4): tables and API for editions with ISBN check. Creating, changing and deleting is covered by tests, not yet tried signed in. The admin log page still needs labels for the three new actions (0040.8f).
- 0040.4f, first half done (0.25.5): word selection and detail, active verse, `#v5`, dock and study sheet in the book view, shared with the running text through hooks in `pages/chapter/`.
- 0040.9 done (0.25.6): start of every column, recorded or estimated. Recorded columns that contradict each other are kept and marked for checking.
- 0040.10 and 0040.11 done (0.25.7): saving and clearing a page with column starts, paragraphs and line count, for maintainers. Checked against a filled throwaway database.
- 0040.4f done (0.25.8): notes, reading ticks, search marks and link passages in the book view; editors switch to "Fließtext" and stay there. Touch selection, range ticking by drag and a real signed-in account were not tried.
- 0040.5f done (0.25.9): panels beside the book for all five tools, marking in both directions. Measured widths match [03](03-book-view.md); at 1280 and 1600 px the book is 29 px narrower than in the draft.
- 0040.12 done (0.25.10): suggestions for pages and editions, accept and reject with a reason. At most 200 open page suggestions and 10 proposed editions per user. The admin log page needs labels for seven new actions (0040.8f).
- 0040.6f done (0.25.11): settings in the "Aa" menu, stored per browser. Open: on a phone, one column at its default width of 34 em is shown at about 9.7 px, because a column cannot get any smaller; a narrower column width helps.
- 0040.14 done (0.25.12): export and import of the editions as `assets/seed/print-layouts/*.csv`. Unlike TSK, the files hold no times, so a page or setting changed locally always wins over the file and is listed as a conflict. Open for 0040.14f: the setup page needs a label for the step `print-layouts-seed`.
- 0040.7f technical part done (0.25.13): a turned page is painted within about 45 to 85 ms (median, production build), before 76 to 300 ms. Line widths are now measured with German letter rules, so some lines break differently than before. **Open: the maintainer's own reading on phone, laptop and 4K.** Not checked: real touch, Firefox and Safari, a screen reader, notes and ticks signed in.
- Design questions from 0040.7f: every word is a tab stop and is announced as a button (as in the flow view); a verse boundary inside a line is not announced; with the English interface the page head says "Philippians" above the title "Philipper"; on a phone a tool opened from the dock can cover the active verse.
- Small faults left from 0040.7f: at 390 px the search chip and long chapter titles in the header wrap to two lines; at the end of the Bible the "next" button probably loses the focus when it becomes disabled.
- 0040.8f done (0.25.14): page "Druckausgaben" at `/print-layouts`, linked in the logo menu, with ISBN search, form, delete and the admin log labels. The form has its own page instead of standing under the list. Not tried with a real signed-in account.
- 0040.9f done (0.25.15): "Seitenaufteilung" in the "Aa" menu, printed page numbers, text running on over book ends, fitting of a column, "erfasst / geschätzt" in the page bar. Notes, ticks, search marks and panels belong to the Bible book of the address; a click on a word of another book on the same page switches to that book. Checked in the browser with a made-up edition of 1150 pages only, never with one from the API.
- 0040.10f and 0040.11f done (0.25.16): editor "Seite erfassen" at `/edit/print-layouts/:id/:page`, linked from the edition and from the page bar of the book view; paragraphs, lines of a short page, warning when the text is too long. It works on the unrevised Elb1871, because the positions belong to it. After "next page" the choice does not move on to paragraphs. **Open: comparing recorded pages with a real printed Bible.**
- 0040.12f done (0.25.17): "Vorschlag senden", own pending state, withdraw, own suggestions with the maintainer's reason on `/print-layouts`; review page "Druckvorschläge" at `/edit/print-layouts` with the current and the proposed page side by side. `ChangeReviewList` did not fit. Walked through once against the real API with throwaway accounts, including recording three pages with seven clicks. Not seen there: the admin log, because `GET api/admin/log` (0020.8) is missing in the repo: `.gitignore` excludes `Log/` folders.
- Follow-up to 0040.12 (0.25.18): accepting a page no longer marks the suggestion for the following page as out of date when only its suggested start was recorded; any other change there still does.
- 0040.13f done (0.25.19): page search `p1100`, `S. 1100`, `Seite 1100`, `page 1100` in the search overlay; opening a page from the running text switches to the book view. A page counts as estimated when one of its columns is.
- 0040.14f done (0.25.19): export in "Wartung", import in "Importe" with preview, mirror mode and report; label of the setup step. Tried with mocked answers only.
