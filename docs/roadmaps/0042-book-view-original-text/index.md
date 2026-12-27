# Roadmap 0042: Original text and zoom in the book view

Folder roadmap (see the `roadmap-folder` skill): open only the file you need.

| File | Content |
|---|---|
| [01-goal.md](01-goal.md) | What is missing, end state, out of scope |
| [02-decisions.md](02-decisions.md) | Maintainer decisions, assumptions, measurements and findings |
| [03-original-pages.md](03-original-pages.md) | Endpoint, where a verse is cut, line breaking, fonts, right-to-left, clicks |
| [04-zoom.md](04-zoom.md) | Zoom steps, input, panning and turning |
| [05-tasks.md](05-tasks.md) | Task table |
| [06-risks.md](06-risks.md) | Risks worth naming before starting |

## Status (2026-12-27)

In progress.

- 0042.2f, 0042.3f: zoom implemented (0.27.0). Pinch was tried with synthetic touch events only, not on a real phone. In the column stage a turned page starts where the lines of the column begin, not at its outer edge, which would cut them off.
