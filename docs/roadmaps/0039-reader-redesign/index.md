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
- With two side columns the icon row for the tools below the heading is gone, as it can only show one tool. It goes everywhere in 0039.5f.
- The left column of a layout with two side columns shows the Grundtext for a stored choice of Verweise or Ähnlich; the choice stays stored for narrower windows.
- The state of the TSK link mode moved from `ChapterPage` to `useTskLinkMode`.
- `HeaderPickerBar` stays until 0039.5f: it now only carries the level slider and the column buttons (header tools slot from 64rem, sticky bar below). The header has two slots now (`pickerSlot.tsx`): the middle one for the book picker at every width, the tools slot from 64rem. The header height of 3rem starts at 64rem instead of 75rem.
- `BibleChapterPicker` is gone; `BiblePage` (`mode="inline"`) and the lemma editor (`placement="page"`, own `chapterHref`) use `BookChapterPicker` too. The lemma editor keeps the trigger in its page head without arrows. `buildPickerGroups`, `PSALM_SECTIONS` and `PickerGroup` were removed with it.
- The chapter heading hides its two arrows from 64rem (the header has them) and keeps them below; `ChapterNavLink` stays for that and for the chapter end.
- The popover opens with the focus on the current chapter (on a narrow screen, where the chapters are not shown, on the current book). Enter on a book chooses it and keeps the focus; Tab leads to the chapters, and arrow keys cross from the last book into them.
- Without a current chapter (book overview, unknown chapter) the first book is chosen so the chapter area is not empty.
- The search field in the header is no longer pushed to the middle: the picker is centred in the space between search and tools, not on the page.
- Header gaps below md shrank from 0.5rem to 0.25rem so "Apostelgeschichte 28" fits at 375 px.
