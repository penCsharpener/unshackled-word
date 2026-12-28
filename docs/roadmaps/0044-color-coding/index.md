# Roadmap 0044: Colour coding of the biblical text

Folder roadmap (see the `roadmap-folder` skill): open only the file you need.

| File | Content |
|---|---|
| [01-goal.md](01-goal.md) | What is missing, end state, out of scope |
| [02-decisions.md](02-decisions.md) | Decisions of the maintainer, assumptions, findings in the code |
| [03-span-investigation.md](03-span-investigation.md) | Can a tag be a span? Measurements, recommended model, span ends |
| [04-model.md](04-model.md) | Layers, styles, reader tags, bulk tags, precedence, DDL |
| [05-api-and-seed.md](05-api-and-seed.md) | Endpoints, chapter answer, permissions, seed |
| [06-rendering.md](06-rendering.md) | Drawing technique, every mark, outlines over columns and pages, several tags on one word, light surfaces |
| [07-editor.md](07-editor.md) | Editor for one's own colour codes: layers, styles, rules, what they hit, exceptions |
| [08-reader-ui.md](08-reader-ui.md) | View: switching on, legend, tagging by selection, touch, re-rendering |
| [09-tasks.md](09-tasks.md) | Task table |
| [10-risks.md](10-risks.md) | Risks worth naming before starting |

## Status (2026-12-28)

All rows are implemented (0.29.0 to 0.29.11, migrations 0088 and 0089), 0044.1f approved by the maintainer, 0044.12 with the review of the code.

Deviations kept:

- Italic is a CSS slant (`skewX`), because EB Garamond is shipped without italics and a real one would move lines. Hebrew stays upright.
- The cardinals are 39 Hebrew and Aramaic and 37 Greek Strong's numbers, more than first planned ([04](04-model.md#word-classes-and-data)).
- The legend sentence about the LXX depends on the data, not on 0043.5: it shows while the shown Septuagint has no MACULA links. That is so for all readers but `Admin`/`Maintainer` until 0043.7a.
- Components beyond the approved plan, still to be approved or renamed: `BookColumnTags`, `BookColorTags`, `ColorRuleDialog`, `ColorAllOccurrences`.

Open:

- A background over a tall gap between lines looks odd; the maintainer decided to keep it as it is.
- Not checked in the review: a revised verse (the dev database has none), Safari, a real phone, and export and import between two installations with a maintainer login.
