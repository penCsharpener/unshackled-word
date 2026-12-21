# 0039 · Header, picker, chapter heading

## Header row

From 64rem: logo menu · `‹ Philipper 4 ▾ ›` centred · version menu · search · switch left column · switch right column (three columns only) · user menu.

Below 64rem: logo menu · `Philipper 4 ▾` · version menu with the short name · search · user menu. The chapter arrows are in the dock. The second sticky bar disappears at every width, so `--picker-bar-h` goes away.

Other pages keep the header without picker and version.

- `‹` and `›` carry the target as name and tooltip ("Voriges Kapitel: Philipper 3"). They are disabled at the ends of the Bible.
- The version menu lists the levels from `reader.levels` and marks the current one. `trackRevisionLevel` stays.

## Picker

One popover with three fixed areas; its size does not depend on the book.

| Area | Content |
|---|---|
| Old Testament | 3 columns of 13, filled downwards |
| New Testament | 2 columns of 14 and 13, filled downwards |
| Chapters | grid of 10 per row for the chosen book, scrolls by itself if the window is low |

- Opens with the current book and chapter marked and focused. Choosing a book only exchanges the chapters.
- Arrow keys follow the visual order, `Enter` chooses, `Esc` closes and returns the focus. Chapters are links, so opening in a new tab works.
- **Below 64rem** it fills the screen in two steps: a switch between the testaments with the books (OT three columns, NT two), then the chapters with a back button. No book name may be cut off.
- Book names in German and English; column widths come from the longer language.

## Chapter

- The heading scrolls away with the text. Beside it are the marker of chapter notes and a "⋯" menu: note on the chapter, reading progress on or off (signed in), "KI neu" (maintainer).
- The progress line of 0038 stays below the heading.
- `SearchMarkBar` and `TskLinkHint` stay reachable while scrolling: they move into a slim sticky strip that exists only while one of them is shown.
- After the last verse, two wide links name their target: "Zurück: Philipper 3" and "Weiter: Kolosser 1".
