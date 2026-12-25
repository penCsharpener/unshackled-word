# 0040 · Book view (phase A)

Draft: [click-dummy.html](click-dummy.html), screen "Lesen". Choose a width in the bar at the top.

## Geometry

Everything is measured in em of the text font, so the page keeps its proportions at every size.

| Value | Default | Set by |
|---|---|---|
| Columns per page | 2 | reader (1 or 2) |
| Lines per column | 50 | reader (30–70) |
| Column width | 19 em, 34 em with one column | reader (16–44 em) |
| Line height, margins, column gap | 1.25 em, 2.9 em, 2.9 em | fixed |

Lines and column width give the page its aspect ratio (0.70 with the defaults). The menu shows it; it is not a setting of its own.

## Line breaking: `lib/bible/bookLayout.ts`

A pure module without React or DOM. Input: words, geometry, word widths, optional column starts and paragraphs. Output: pages → columns → lines → words.

- Widths are measured once per word on a canvas at 200 px and stored in em. The font size on screen never enters the calculation.
- Every line is its own element with `white-space: nowrap`. The browser therefore cannot break a line again.
- Lines are justified by word spacing. If more than 3.2 spaces would have to be added to a gap, the line stays ragged.
- A chapter starts on a new line with a number two lines high and needs two free lines. With the number in the margin it needs one. A Bible book starts with its name, four lines high. At the top of a page with two columns it stands over both, and the second column begins below it; where only one column is shown (phone), it stands over the first. A printed book that begins further down keeps its title within its column.
- Several verses starting in one line share one entry in the margin ("4 5").
- With "Jeder Vers auf neuer Zeile" (all chapters or single ones) there are no asterisks.

## What is visible

`pickBookStage(width, height, geometry, minFont)` returns one of three stages. It looks at the centre area, not at the window, so opening a side panel works without extra rules.

| Stage | Condition | Neighbour |
|---|---|---|
| Two pages | both fit completely at the smallest font or larger | none |
| One page | the page plus 1.6 em fits in the width | edge of the other page, on the inner side |
| One column | otherwise | first or last letters of the other column |

A left page or column is aligned to its outer margin, so the neighbour shows on the right. For a right one it is the other way round. When the window changes, the stage may change, but the active verse stays visible.

Measured in the draft with the defaults and all panels open:

| Window | Centre | Stage | Font |
|---|---|---|---|
| 390 × 844 | 388 px | column, scrolls vertically | 14.6 px |
| 820 × 1180 | 818 px | page | 15.1 px |
| 1280 × 800 | 654 px | page, scrolls vertically | 13.0 px |
| 1600 × 900 | 814 px | page, scrolls vertically | 16.0 px |
| 1920 × 970 | 724 px | page | 12.8 px |
| 2560 × 1330 | 1364 px | two pages | 14.3 px |
| 3840 × 2050 | 2644 px | two pages | 28.1 px |

All eight widths of the draft (these and 1100 px) gave identical lines.

## Turning

Wheel, trackpad, swipe, `PageUp`/`PageDown`, the arrow keys and the buttons in the page bar all call the same `step(±1)`. One wheel gesture turns once: after a turn, further wheel events are ignored for 350 ms. While a word is selected, `←` and `→` step through words as today. With "reduced motion" the page changes without sliding.

## Side panels

- From 120rem both panels have the fixed width they have at 1920 px today (about 37.3rem). The centre takes the rest.
- From 80rem to 120rem one panel and the book share the width equally, as today.
- Below 80rem there is no panel. The dock and the study sheet of 0039 are used unchanged.
- A panel lists the verses of the visible pages or column in its own scroll area. Selecting a verse on either side marks it on both and scrolls the list to it. Turning a page moves the list to the first new verse.
- The word detail covers the same panel as in 0039. If that panel is hidden, it opens as the bottom sheet.

## Address

The route stays `/bible/:bookId/:chapter`. When a turn leaves the chapter, the address is replaced with the chapter of the active verse, without a new history entry. `#v5` opens the page that contains verse 5.

## Settings

| Key | Value |
|---|---|
| `uw.reader.view` | `flow` (default) or `book` |
| `uw.book.geometry` | columns, lines, column width, verse per line (all or single chapters), chapter numbers in the margin |
| `uw.book.stage` | most pages at once (1 or 2), smallest font |
| `uw.book.edition` | id of the edition, empty = free layout |

New components, to approve before their row: `BookView` (area, stage, turning), `BookPage` (one page), `BookPageBar`, `ReaderViewMenu` ("Aa" in the header), `VerseListPane` (panel list).

## Hyphenation

- The browser's own hyphenation cannot be used: the lines are broken by the app, and browsers differ. `lib/bible/hyphenation.ts` runs Liang's algorithm with the TeX patterns `hyph-de-1996` (MIT; the maintainer chose the file in the repo over an npm package, 2026-12-25). To update, replace the file with the published one.
- A word is broken only where the line would otherwise stay ragged or get gaps wider than 2.5 spaces, only from 6 letters on, and in at most 3 lines in a row.
- A word is never broken over a column or page border.
- Both parts are the same word: they are marked together, and only the first one is in the tab order.
- Changing the patterns or these limits moves lines, and in the free layout pages, in every book.
