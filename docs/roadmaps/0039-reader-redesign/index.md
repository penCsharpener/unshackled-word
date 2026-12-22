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
| 0039.7f | done (0.24.6) |
| 0039.8f | done (0.24.7) |
| 0039.9 | documentation done (0.24.8, with the fixes of the review); the device test by the maintainer is open |

Deviations so far:

- The peek sheet is 12rem high instead of about 11rem, otherwise the form line is cut off. Its header also shows the reference.
- `WordInfoCard` stays: the original words of the side columns use it on hover.
- The mapping line does not say who confirmed a mapping, because the API does not return it.
- `uw.reader.inline` came with the row that uses it (0039.7f).
- `g` shows a hidden left column again first, then goes through its tabs. It no longer hides the column.
- Septuagint words keep their own detail card on a click, because they are not mapped to German words directly.
- A word of a revised verse counts as mapped only while it is translated from the same Strong's number as in the Elberfelder 1871.
- "Vers wählen" closes an open word, because its fly-out would cover the study data of the verse. On touch the action is left out: the icons show on the active verse only, so a verse is chosen by its number (without tracking) or by a word.
- In the pane the text stands below each reference, so there is no hover card. The original text of a reference shows there while "Bearbeiten" is on; under each verse the hover card stays.
- The fourth verse icon needs its reserved space too, so in some verses the icons take an empty line of their own.
- The icon row (`SidePanelModeToolbar`) is gone since 0039.5f. Below 80rem, where there are no tabs, the choice of the study tool (off plus the tools, one at a time) lived in the "⋯" menu beside the chapter heading as a group of radio entries (0039.5f). 0039.6f replaced it with the dock below 64rem, 0039.7f with one switch per tool (menu checkboxes) from 64rem to 80rem.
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
- `ReaderLayout` has a new field `dock` (true only below 64rem); the "⋯" menu lost the tool radio group there.
- 0039.7f: `uw.reader.inline` is the set of tools under the verses (several, stored in the order of the rows; `uw.sidePanel` is taken over once while the key is absent, an empty value counts as chosen). Without side columns the tools stand under the verses in the fixed order Grundtext, LXX, Satzbau, Verweise, Ähnlich; from 80rem nothing changed (the stored set is ignored there). `G` without columns goes through the tools one at a time (none, first, … last, none; several at once count as none).
- Verweise and Ähnlich under a verse are `VerseRefsCompact` (first five as short links, "+N"). Below 64rem a tap makes the verse the active one and opens the sheet on that tool (the texts are loaded for that verse only). Between 64rem and 80rem there is no sheet, so the tap opens the same content under the verse, in place (the sheet content without head and switch, via `StudyToolContext`), for as long as that verse is the active one. Chosen over a popover: no positioning, no second place for the TSK tools. Tools with nothing to show for a verse (no references, no similar hits) leave no row.
- Under the verses `VerseSide` only does Grundtext, LXX and Satzbau (as before, one step smaller and muted by `.verse-side` in a `single` layout, the Greek one font step down); its `tsk` and `similar` modes, the per-verse flash of the TSK pills (`wordFlash`) and the link mode inline are gone. Link mode and the TSK editing tools exist in the side columns (80rem and wider) and in the sheet only, as 06 says; at 64–80rem the head above the verses (Wichtige / Bearbeiten …) still offers them for the pane that opens in place.
- Options and status of the tools under the verses: from 64rem a `SidePanelRail` head per tool stands above the chapter text; below 64rem only a failed tool shows its head (with "Erneut versuchen"), the rest is in the sheet.
- The switch "Unter jedem Vers zeigen" is the first element of every sheet tab except Wort (also the LXX sub-tab); the dock dot is on Grundtext for Grundtext or LXX; the accessible name of a dock button with a dot is "Verweise, wird unter jedem Vers gezeigt".
- `Tabs` got the prop `fit` (less padding, tabs grow to fill the row) for the tab bar of the sheet: all five tabs fit at 375 px in German and English.
- Removed: the "Studienwerkzeug (G)" radio group of the "⋯" menu (`toolGroup`, `toolOff`), `inlineMode` state, the single-tool `rowTool`, and the test "under the verses still shows the hover card in link mode" (the inline `CrossReferenceList` under a verse is gone).
- `revealWord` and `scrollToVerse` do not count the dock as covered space; only the sheet does.
- The Septuagint is a sub-tab of Grundtext in the sheet (a second `Tabs`); the dock never shows more than four tool buttons plus the two chapter arrows.
- 0039.8f: `SidePanelRail` was not removed but became the content of the tool heads; it is now `StudyToolOptions` (`pages/chapter/StudyToolOptions.tsx`, fed by `StudyToolHead`), with its row in `Components.md`. 07 lists the old name as removed: read it as the old rail beside the chapter heading.
- 0039.8f: `--margin-card-w` was still meaningful (minimum width of the fly-out card and of the free margin) and is now `--reader-flyout-min-w`. `--reader-head-h` stays (see above).
- 0039.8f: `CrossReferenceList` lost the variant `details` and its prop `truncated` (no caller since the word box moved into the fly-out); its test block now checks the labels with `inline`. The keys `bible.wordDetail.crossReferences*` went with it. `bible.mapping.headerInfo.lemma` became `bible.mapping.wordInfo.lemma`.
- 0039.8f: 28 more unreferenced i18n keys of other features were removed from both language files (checked against dynamic patterns such as `${config.prefix}.title`, `loading${kind}`); `bible.sidePanel.loading*` and `error*` are built dynamically and stay.
- 0039.8f: comments that spoke of the slider or the rail now speak of the version menu and the tool heads; `sliderStops` is `levelStops`. `readTskOnlyHighlighted` and `scrollToVerse` are no longer exported (no outside caller).
- Review after 0039.8f (0.24.8): the switch "Verknüpfen" did nothing outside the side columns, because link mode was only available while the TSK stood in a column. It now also works on the tab Verweise of the open sheet and between 64 and 80rem while Verweise is shown under the verses; dragging stays a desktop feature. Esc in the version or "⋯" menu closed the open word too (the menu now takes its Esc, and the reader ignores keys inside a menu). Closing a dock sheet returns the focus to its dock button. The texts opened in place under a verse (64–80rem) stay closed once another verse became active, instead of coming back with the verse. Hiding the right column and changing the chapter no longer leave a stale scroll anchor behind.
- A click on an original word under the verses (below 80rem) also selects the German word it is mapped to, as in the left column (maintainer, 2026-12-21; 0.24.9).
- The Satzbau popup "Legende und Quelle" also closes on a click outside and names its panel (`aria-controls`). The grip of the study sheet is a touch target only (hidden from screen readers and the tab order), so the sheet has one "Schließen" button (0.24.10).
- After the redesign (maintainer, 2026-12-22; 0.24.11): with two columns both are equally wide. Verweise stand in the row of each verse again from 64rem (`VerseRefsRow`), as references only with the text on hover, instead of the pane with full texts; the sheet below 64rem keeps the texts (no hover there). Grundtext, LXX and Satzbau in a column show the verse number.
- Verse numbers look the same everywhere (maintainer, 2026-12-22; 0.24.12): the number column of the reading progress is also used without it and in the side column (Grundtext, LXX, Satzbau).
- From 120rem the three columns are equally wide and grow with the screen; the reader has no maximum page width any more, the 65ch limit applies only without side columns below 120rem (maintainer, 2026-12-22; 0.24.12).
