# 0040 · Decisions

## Confirmed by the maintainer (2026-12-25)

- **Two phases:** first a book view with a free layout, then printed editions.
- **Lines never change.** The font may shrink smoothly. At a threshold the view goes from two pages to one page to one column.
- **Turning pages:** two pages move by two, one page goes left, right, next left, one column goes through all four columns of the open book. Movement is horizontal.
- **Width:** at 1920 px one page is shown, on wider screens (up to 4K) both as soon as they fit. In the book view the side panels keep a fixed width and only the centre grows. Below 1920 px the columns stay as they are today and less of the book is visible.
- **Side panels** list all verses of the visible page and follow it, because rows can no longer line up with the German verses.
- **Editing:** logged-in users suggest, maintainers merge. Everyone, also without an account, can read with any edition.
- **Breakpoints:** between 1024 and 1280 px the reader behaves as it does below 1024 px, with the word detail in the bottom sheet. This applies to both views.
- **Verse numbers** stand in the margin, left of a left column and right of a right column. Asterisks separate the verses in the text.
- **Empty lines** are the only extra spacing. A new line or paragraph alone adds none.
- **Section headings are never recorded.**
- **The text font is EB Garamond** (SIL OFL, regular and semibold). It ships with the app together with its licence file. Today `--font-scripture` is a list of system fonts, so two devices would break lines differently.
- **A page that is too high** at the smallest readable font (12 px, adjustable) scrolls vertically first and turns at its end. This affects phones and laptops with about 900 px height or less.
- **Settings per edition, stored in the database** ([04](04-print-editions.md)): whether a Bible book starts on a new page or the text runs on, whether even pages are left or right, and whether the page search may open an estimated page directly.

## Fixed behaviour

Not tied to an edition, because it also applies without one:

- The free layout starts every Bible book on a new left page and numbers pages per book.
- A side panel that is hidden with its header button gives its room to the book. In "Fließtext" it keeps its place, as today.
- Mapping editor, revision editor and "KI neu" open in "Fließtext" at the same verse.
- Positions are recorded on Elb1871 words. Other versions follow through `basePositionInVerse`; a word without a base takes its share of the verse.

## Findings

- **The client must know a whole Bible book.** A page can only be computed if everything before it is known. Psalms is the largest book: 2,525 verses, 38,535 words; the endpoint answers 468 KB JSON, 111 KB compressed. `chapterWords` is far larger per word, so the book text gets its own small endpoint.
- **The longest words have 31 characters** ("Geschlechtsregisterverzeichnis,"). A column needs at least about 16 em, otherwise such a word does not fit without being split.
- **`readerLayout.ts` already decides all columns.** Dropping the 64rem layout is one entry in that table plus its CSS and tests.
- **Word ids change on a rebase.** Notes and TSK links therefore store `HebRefId`, `PositionInVerse` and the quoted word. Editions do the same.
- **The suggestion workflow exists** for TSK (migration 0046): pending, accepted, rejected, superseded, and a check whether the target changed meanwhile. It is copied, not reinvented.
- **The reader scrolls the window.** The book view does not: it is as high as the window and has its own area. Reading marks, `#v5` links and the sticky strip depend on window scrolling and need a second path.
