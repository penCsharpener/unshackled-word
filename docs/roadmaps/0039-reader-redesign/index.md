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

Everything else is planned. Deviations so far:

- The peek sheet is 12rem high instead of about 11rem, otherwise the form line is cut off. Its header also shows the reference.
- `WordInfoCard` stays: the original words of the side columns use it on hover.
- The mapping line does not say who confirmed a mapping, because the API does not return it.
- While both side columns are not there yet, 120rem has the left column only, and the fly-out opens in the free right margin.
- `uw.reader.right` and `uw.reader.inline` come with the rows that use them (0039.3f, 0039.6f).
- `g` shows a hidden left column again first, then goes through its tabs. It no longer hides the column.
- Septuagint words keep their own detail card on a click, because they are not mapped to German words directly.
- A word of a revised verse counts as mapped only while it is translated from the same Strong's number as in the Elberfelder 1871.
