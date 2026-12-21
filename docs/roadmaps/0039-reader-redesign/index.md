# Roadmap 0039: Reader redesign

Folder roadmap (see the `roadmap-folder` skill): open only the file you need.

| File | Content |
|---|---|
| [01-goal.md](01-goal.md) | What is wrong today, end state, out of scope |
| [02-decisions.md](02-decisions.md) | Decisions, assumptions to confirm, code findings |
| [03-layout.md](03-layout.md) | Columns, breakpoints, the one place that decides where the fly-out opens |
| [04-word-detail.md](04-word-detail.md) | Selecting a word, content of the fly-out and the mobile sheet |
| [05-header-and-picker.md](05-header-and-picker.md) | Header row, book picker, version menu, chapter heading and end |
| [06-mobile.md](06-mobile.md) | Bottom dock, study sheet, study data under each verse |
| [07-components.md](07-components.md) | New, changed and removed components; stored settings |
| [08-tasks.md](08-tasks.md) | Task table |
| [09-risks.md](09-risks.md) | Risks worth naming before starting |
| [Draft on claude.ai](https://claude.ai/artifact/G5s7D9H8KZJJtbVTi1xayL) | 13 clickable screens, private to the maintainer |

## Status (2026-12-21)

| Row | State |
|---|---|
| 0039.1f | done (0.24.0) |
| 0039.2f | done (0.24.1) |
| 0039.3f | done (0.24.2) |
| 0039.4f | done (0.24.3) |
| 0039.5f | done (0.24.4) |
| 0039.6f | done (0.24.5) |

Everything else is planned. Deviations so far:

- The peek sheet is 12rem high instead of about 11rem, otherwise the form line is cut off. Its header also shows the reference.
- `WordInfoCard` stays: the original words of the side columns use it on hover.
- The mapping line does not say who confirmed a mapping, because the API does not return it.
- `uw.reader.inline` comes with the row that uses it (0039.6f).
- `g` shows a hidden left column again first, then goes through its tabs. It no longer hides the column.
- Septuagint words keep their own detail card on a click, because they are not mapped to German words directly.
- A word of a revised verse counts as mapped only while it is translated from the same Strong's number as in the Elberfelder 1871.
- "Vers wählen" closes an open word, because its fly-out would cover the study data of the verse. On touch the action is left out: the icons show on the active verse only, so a verse is chosen by its number (without tracking) or by a word.
- In the pane the text stands below each reference, so there is no hover card. The original text of a reference shows there while "Bearbeiten" is on; under each verse the hover card stays.
- The fourth verse icon needs its reserved space too, so in some verses the icons take an empty line of their own.
- The icon row (`SidePanelModeToolbar`) is gone since 0039.5f. Below 80rem, where there are no tabs, the choice of the study tool (off plus the tools, one at a time) lives in the "⋯" menu beside the chapter heading as a group of radio entries. 0039.6f/0039.7f replace it with the dock.
- The left column of a layout with two side columns shows the Grundtext for a stored choice of Verweise or Ähnlich; the choice stays stored for narrower windows.
- The state of the TSK link mode moved from `ChapterPage` to `useTskLinkMode`.
- The header has three slots now (`pickerSlot.tsx`): the middle one for the book picker at every width, the version slot before the search, the tools slot (column switches) after it from 64rem. `HeaderSlot` fills them (in place where there is no header, as in tests). The header height of 3rem starts at 64rem. The wide search bar of the header is now the magnifier button at every width, after the version menu.
- `BibleChapterPicker` is gone; `BiblePage` (`mode="inline"`) and the lemma editor (`placement="page"`, own `chapterHref`) use `BookChapterPicker` too. The lemma editor keeps the trigger in its page head without arrows. `buildPickerGroups`, `PSALM_SECTIONS` and `PickerGroup` were removed with it.
- Below 64rem the chapter changes only through `ChapterEndNav`, the picker and `←`/`→` until the dock of 0039.6f; the arrows beside the heading are gone with `ChapterNavLink`.
- The popover opens with the focus on the current chapter (on a narrow screen, where the chapters are not shown, on the current book). Enter on a book chooses it and keeps the focus; Tab leads to the chapters, and arrow keys cross from the last book into them.
- Without a current chapter (book overview, unknown chapter) the first book is chosen so the chapter area is not empty.
- The search field in the header is no longer pushed to the middle: the picker is centred in the space between search and tools, not on the page.
- Header gaps below md shrank from 0.5rem to 0.25rem so "Apostelgeschichte 28" fits at 375 px.
- Row 0039.5f: the version menu shows the short `code` of a level below 64rem (the API has no short name). The names are the ones the API returns; the development database has "Elberfelder 2027" and "Elberfelder 2027 Extra", no "Elberfelder 1871".
- The chapter heading and the side heads share the first row of the reader grid. The side heads are sticky grid items over the whole chapter, the heading scrolls away. With side columns that row is at least 7rem high, and `.reader-columns` sets `--reader-head-h` in CSS (verse scroll margin, pane card) instead of measuring it; `--reader-sticky-top` is an alias of the app header height. 0039.8f must not expect `--reader-head-h` to be gone.
- All side heads have a minimum height of 7rem. The Satzbau source and legend moved behind a button "Legende und Quelle" (a popover over the text) so its head is as high as the others. A head with many wrapped switches (maintainer, narrow left column) can still be higher.
- A route can set `handle: { spacing: "tight" }` (the chapter): on a phone `main` starts 0.5rem below the header, so verse 1 starts about 124 px from the top.
- Below 64rem the header picker trigger may wrap to two lines instead of truncating; logo and version menu lose their chevron below `md` / `lg`.
- Space of the verse icons: not changed. Reserved inline space is what keeps the text still on hover; laying the icons over the verse end would cover the last word, and there is no free gutter on a phone. Some verses (Philippians 4:7 at 1440 px) keep their extra line.
- The syntax hover tip (`.word-tip-strip`) sits below the header at every width now, as there is no second sticky bar any more.
- 0039.6f: the dock opens the sheet in its expanded view (62 % of the height) on the tab of the tool; the text above stays tappable. A tapped word, a verse step and a tap on an original word in the sheet keep the sheet open; a word switches it to the tab Wort, stepping a verse closes the open word (the Wort tab then asks for a word).
- `--reader-clear-h` is the one token the floating button, toasts and page end read: height of the sheet while one is open, else of the dock (`--dock-h`, 3.5rem plus safe area), else nothing. `--sheet-h` stays the sheet's own height.
- Opening a tool in the sheet the first time starts its chapter data, which re-renders the page once (`StudySheetStore.requested` grows). After that, opening, switching tabs, stepping verses and closing do not re-render the page (render-count test).
- The dock has no state for "tool is on" yet and no dots: the sheet covers it while a tool is open. 0039.7f adds the dots (`DockTool`) and the switch "Unter jedem Vers zeigen".
- `ReaderLayout` has a new field `dock` (true only below 64rem); the "⋯" menu loses the tool radio group where it is true and keeps it from 64rem to 80rem until 0039.7f.
- `revealWord` and `scrollToVerse` do not count the dock as covered space; only the sheet does.
- The Septuagint is a sub-tab of Grundtext in the sheet (a second `Tabs`); the dock never shows more than four tool buttons plus the two chapter arrows.
