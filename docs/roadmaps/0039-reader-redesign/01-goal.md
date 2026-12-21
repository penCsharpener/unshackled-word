# 0039 · Goal

## What is wrong today

- **The header does not say where you are.** The picker shows "AT" and "NT". The version is a slider whose name appears only as a hover tip.
- **A phone loses its first third to controls.** At 390 × 844, header, picker bar, heading and icon row take about 245 px before verse 1.
- **Five unlabelled icons** switch the side panel. The note action and the reading switch sit in the same row.
- **Between 1200 and 1920 px space is wasted.** The original text can stand beside the German only from 120rem. At 1440 px the text sits on the left and more than half of the page is empty.
- **One word opens two different cards**, one on hover and one on click. The pinned card gives about ten rows the same weight, mixes in the cross references of the verse and covers about 65 % of a phone screen.
- **The picker moves under the pointer.** Opening a book with many chapters pushes the other books down, and books run across instead of down.

## End state

- One header row: menu, `‹ Philipper 4 ▾ ›`, version by name, search, column switches, menu.
- The page uses its width: one, two or three columns. Original text, Septuagint and syntax stand on the left, the German in the middle, cross references and similar verses on the right.
- Clicking a word selects it and opens one fly-out. The German text does not move by a pixel.
- On a phone, a bottom dock opens the study tools, and each tool can also be shown under every verse.
- Where the columns and the fly-out go is decided in one small module, so a later change of mind is a change of a few lines.

## Out of scope

- Any backend, API or database change. Every request the design needs exists.
- The content of the study tools: TSK curation, syntax arcs, Daniel's two Greek forms and editions move as they are.
- The mapping editor, the revision editor, the notes overlay and the search overlay, except where they are opened from.
- Pages other than the reader. `BiblePage` keeps working with the new picker.

## Deferred

- Columns the reader can resize or reorder.
- The right column following the scroll position instead of the active verse.
- A German gloss in the word detail; the lexicon data is English.
