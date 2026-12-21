# 0039 · Layout

## Columns

| Width | Columns | Word detail | Verse data (TSK, Grundtext …) |
|---|---|---|---|
| below 64rem | German | bottom sheet | study sheet, optionally under each verse ([06](06-mobile.md)) |
| 64rem to 80rem | German, with the right margin of today | fly-out in the right margin | under each verse, chosen in the column switch menu |
| 80rem to 120rem | left, German | fly-out covers the left column | left column, all five tools |
| from 120rem | left, German, right | fly-out covers the right column | left: Grundtext, LXX, Satzbau; right: Verweise, Ähnlich |

Each side column can be hidden with a button in the header. If the column the fly-out would cover is hidden, the fly-out takes the free margin on that same side.

## One module decides

`lib/bible/readerLayout.ts`, pure and without React:

```ts
type FlyoutPlacement = "over-left" | "over-right" | "margin-right" | "sheet";
interface ReaderLayout {
  minWidth: string;                 // rem, matches a breakpoint token
  left: readonly StudyTool[];       // tabs of the left column, empty = no column
  right: readonly StudyTool[];
  flyout: FlyoutPlacement;
}
const READER_LAYOUTS: readonly ReaderLayout[]; // the table above, one entry per row
```

- `useReaderLayout()` returns the matching entry. No component checks a width itself.
- `ReaderColumns` and `WordFlyout` get the result as props and write it to `data-columns` and `data-flyout`. `index.css` places them by these attributes only.
- Moving the fly-out from left to right at 80rem is a change of one word in this table. A new placement is one more value plus one CSS rule. A test runs every placement against every column count, so an unused combination cannot rot.
- Widths are tokens: `--breakpoint-reader-two`, `--breakpoint-reader-three`, `--reader-left-w`, `--reader-right-w`.

## Rules

- **The German column keeps width and position** when the fly-out opens or closes. The fly-out is laid over a column and never takes part in the grid.
- **Left column:** Grundtext, LXX and Satzbau are aligned row by row with the verses, as the rail does today from 120rem. A longer original text makes the row higher. `VerseSide` is reused.
- **Verweise and Ähnlich** are too long for rows. They show the active verse in a sticky pane with its own scrolling, on either side.
- **Scrolling:** the window scrolls. Column heads and the fly-out are sticky below the header (`--reader-sticky-top`). Changing a tab or hiding a column keeps the active verse at its height; the scroll anchor in `useChapterSidePanel` already does this for the mode switch.
- **Wide editors:** `ReaderWide` covers all columns while the mapping editor is open.
- **Right to left:** the Hebrew column aligns to the right inside its own column; the column order does not change.

## Active verse

One value outside React, `lib/bible/activeVerse.ts`, built like `chapterStore` of 0038. A verse row subscribes to its own state only. It is set by selecting a word, by "Vers wählen", by a link to a verse (`#v5`), and starts at verse 1. Closing the fly-out keeps it.
