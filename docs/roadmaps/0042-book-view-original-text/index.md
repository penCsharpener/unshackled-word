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
- 0042.4, 0042.7: `GET api/originalText/{book}` implemented. Psalms is 1.56 MB uncompressed; brotli (what browsers get) 301 KB original and 257 KB LXX, gzip 246 KB and 244 KB. A request takes about 0.2 s, a 304 about 0.15 s (dev build).
- Found on the way and fixed (0.27.1): where one Elb1871 verse holds two STEP verses (Num 7:88, Ps 13:6, 34:22, Isa 63:19, 2 Cor 13:12), "Grundtext" mixed the words of both by position. They now follow each other.
- 0042.1f, 0042.4f, 0042.5f: Greek and Hebrew pages implemented (0.27.2), font Noto Serif Hebrew. The interim hint of 0042.4f for the Old Testament was not needed. Of the recorded pages turned through, none is higher than normal; the estimated page 5 (Genesis 5) is.
- 0042.6f, 0042.7f: clicks on original words and the LXX implemented (0.27.3). Checked in Firefox on the test database: Psalm 3:2 opens "Jahwe", page 1300 opens in Greek, pages 591–596 show the same verses in the LXX as in German, 1 Samuel 17:12–31 has dashes, Malachi to Matthew and back. Ticking is covered by tests only (needs an account). Pages with long additions become much higher (Daniel 3, Esther 1).
