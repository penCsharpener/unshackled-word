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

## Status (2026-12-25, 0.25.20)

All rows of [05](05-tasks.md) are implemented (0.25.0 to 0.25.19) and were reviewed against this roadmap (0040.15). The roadmap is finished except for what only the maintainer can check. Where the code is: [architecture.md](../../claude/architecture.md); the decisions: [decisions-features.md](../../claude/decisions-features.md).

### Only the maintainer can check

- Reading one letter in the book view on a phone, a laptop and a 4K screen (0040.7f).
- Recording pages with a printed Bible at hand and comparing them with the book view (0040.10f). If more than about one page in twenty warns "zu lang", change the column width of the edition first ([06](06-risks.md)).
- The legal side of recording page data ([06](06-risks.md)).

### Checked in 0040.15

On a throwaway database, with accounts and over HTTP: access of anonymous visitors, users and maintainers to every endpoint of the editions; export, emptied tables, import with an identical columns answer; a local change kept and listed; mirror mode with preview; two suggestions for consecutive pages accepted one after the other. In the browser (headless Chromium): export in "Wartung", import and mirror preview in "Importe", page search on an edition from the API, two pages side by side after it, reload.

Fixed: an edition could be given fewer lines than a recorded page has, and that page was then lost with export and import (now refused like a page outside the edition, also by the import); the author of a suggestion was not told that it is out of date when only a paragraph had been added to the page.

### Added after the roadmap

0.25.22 (2026-12-25, requested by the maintainer): Bible books on a new right page, chapter numbers in the margin, indented paragraphs, verses on new lines for single chapters ([04](04-print-editions.md#chapters-paragraphs-and-verses)).

0.25.23 (2026-12-25, requested by the maintainer): the form shows Genesis 1:1–10 at the typed column width with its number of lines, so that the width can be guessed instead of measured. The text comes from `passageText`; paragraphs are left out.

0.25.24 (2026-12-25, requested by the maintainer): long German words are hyphenated in the book view, the page editor and the previews ([03](03-book-view.md#hyphenation)).

0.25.25 (2026-12-25, requested by the maintainer): the page editor puts every verse of a page on a new line with one button ([04](04-print-editions.md)).

0.25.26 (2026-12-25, requested by the maintainer): the digits 1 to 4 choose what the next click sets in the page editor ([04](04-print-editions.md)).

0.25.27 (2026-12-25, requested by the maintainer): the preview of a page numbers its lines ([04](04-print-editions.md)).

0.25.28 (2026-12-25, requested by the maintainer): `+` and `-` open the next and the previous page in the page editor ([04](04-print-editions.md)).

0.25.29 (2026-12-25, requested by the maintainer): the title of a book at the top of a page stands over both columns, and the second one begins below it ([03](03-book-view.md)); the line numbers of the preview begin with 5 there; saving and undoing moved into the sticky bar of the page editor ([04](04-print-editions.md)).

### Deviations

- The address names the first verse that begins on the page, so a page on which chapter 4 starts halfway is still "3" after turning.
- The footer with the privacy link is hidden in the book view.
- At 1280 and 1600 px the book is 29 px narrower than in the draft.
- With one column at its default width of 34 em a phone shows about 9.7 px, below the smallest font, because a column cannot get any smaller; a narrower column width helps.
- The form for an edition has its own page instead of standing under the list. The review page does not use `ChangeReviewList`, it did not fit.
- After "next page" the choice in the editor does not move on to paragraphs.
- The editor always works on the unrevised Elb1871, because the positions belong to it.
- With an edition, notes, ticks, search marks and panels belong to the Bible book of the address; a click on a word of another book on the same page switches to that book.
- At most 200 open page suggestions and 10 proposed editions per user.
- A page cleared here, or an edition deleted here, stays gone in an import and is listed in the report (decided 2026-12-25, unlike TSK; [rules](../../seed-manifest.md#printed-editions-printlayouts)). Removals from before 0.25.21 are not known.

### Open points

- Not tried: real touch (swipe, selecting words, ticking a range by drag), Firefox and Safari, a screen reader, notes and ticks in the book view with a real account. Revised verses in the book text are covered by unit tests only, because the dev database has none.
- Every word is a tab stop and is announced as a button (as in the flow view). A verse boundary inside a line is not announced.
- With the English interface the page head says "Philippians" above the title "Philipper".
- On a phone a tool opened from the dock can cover the active verse.
- At 390 px the search chip and long chapter titles in the header wrap to two lines.
- At the end of the Bible the "next" button probably loses the focus when it becomes disabled.
- `GET api/admin/log` (0020.8) is missing in the repo, because `.gitignore` excludes `Log/` folders. The entries of the editions are written, but cannot be seen on the admin log page.
- The setup page has no labels for the steps `grammar-additions-seed`, `grammar-forms` and `grammar-glosses-seed`; they are older than this roadmap.
