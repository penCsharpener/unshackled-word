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

Implemented, with the follow-ups of 2026-12-27 (German in the side pane, speaker colours on the original words). Only checks by the maintainer are open.

| Rows | State |
|---|---|
| 0042.2f, 0042.3f (zoom) | done, 0.27.0 |
| 0042.4, 0042.7 (endpoint) | done, 0.27.1 |
| 0042.1f, 0042.4f, 0042.5f (Greek and Hebrew pages) | done, 0.27.2 |
| 0042.6f, 0042.7f (clicks, LXX) | done, 0.27.3 |
| 0042.8 (fit report), 0042.10 (docs) | done, no code change |
| 0042.1 (import of the 37 test pages) | **open, maintainer**: done on the test database only; run "Importe" on your own database and read the conflicts with the 7 pages there |
| 0042.9f (devices) | **open, maintainer**: real phone (pinch was tried with synthetic touch events only), Safari, 4K screen, light and dark, German and English, reading Psalms 1–11 and Revelation 1–3, placement of points and accents |

### Deviations and findings

- Zoom: in the column stage a turned page starts where the lines of the column begin, not at its outer edge, which would cut them off.
- The interim hint of 0042.4f for the Old Testament was not needed.
- `GET api/originalText/{book}`: Psalms is 1.56 MB uncompressed; brotli (what browsers get) 301 KB original and 257 KB LXX, gzip 246 KB and 244 KB. A request takes about 0.2 s, a 304 about 0.15 s (dev build).
- Found on the way and fixed (0.27.1): where one Elb1871 verse holds two STEP verses (Num 7:88, Ps 13:6, 34:22, Isa 63:19, 2 Cor 13:12), "Grundtext" mixed the words of both by position. They now follow each other. The review found that the panel "Grundtext" and the texts of cross references still sorted them by position (Ps 34:22, 2 Cor 13:12); both now keep the order of the server. The queries of the mapping editor and of the mapping agents were not touched.
- 1 Samuel 20:42 and 21:1 share one STEP verse, so its 27 words stand in both verses, as in the chapter view. It is the only such place.
- Two original words mapped to the same German word share one detail: a click on the second one closes it, as in the side panel.
- Fixed in the review: with "LXX" chosen, clicks in the New Testament did nothing unless the panel "Grundtext" was open; a word of another Bible book on the same pages turned to the page where its verse begins and did not open; the title of the word detail briefly named the chapter before; switching the text of a zoomed page scrolled away to the active word; key `t` lost the keyboard focus; a card opened right after loading closed again.
- Checked in Firefox on the test database: Psalm 3:2 opens "Jahwe", page 1300 opens in Greek, pages 591–596 show the same verses in the LXX as in German, 1 Samuel 17:12–31 has dashes, Malachi to Matthew and back. Ticking is covered by tests only (needs an account).

### Fit report (0042.8)

At most one test column in twenty may be too high; none of the 71 recorded columns is, in any text. The profiles stay as they are.

| Pages, text | Columns | On pages set smaller (smallest) | Too high | Links separated at mid-verse cuts |
|---|---|---|---|---|
| Recorded, Hebrew | 16 | 2 (0.97) | 0 | 6 of 108 (5.6 %) |
| Recorded, Greek NT | 55 | 4 (0.97) | 0 | 12 of 1117 (1.1 %) |
| Recorded, LXX | 16 | 0 | 0 | no links |
| Free, Psalms, Hebrew | 104 | 14 (0.94) | 0 | 82 of 1290 (6.4 %) |
| Free, Psalms, LXX | 104 | 6 (0.94) | 0 | no links |
| Free, Jeremiah, Hebrew | 101 | 66 (0.88) | 0 | 110 of 2774 (4.0 %) |
| Free, Jeremiah, LXX | 101 | 0 | 0 | no links |
| Free, Esther, Hebrew | 15 | 14 (0.94) | 0 | 13 of 425 (3.1 %) |
| Free, Esther, LXX | 15 | 8 (0.85) | 4 (median 27, up to 57 lines over) | no links |

In long prose in the free layout Hebrew is often a little smaller than its profile size (Jeremiah, Esther), though still larger than the German.

**Known open point:** pages with long LXX additions become much higher than the others: Esther up to 107 lines and Daniel 3 (addition of 1,064 words after 3:23) 140 lines, against 50. Behaviour unchanged.

How the numbers were made: a throwaway script in the console of the Vite dev server (Chromium, API with all 37 pages of edition 1) imported the app's own modules (`editionWindow`, `placeColumns`, `layoutColumns` or `layoutBook`, `layoutOriginal`, `cutOriginal`) and measured with the shipped fonts; it takes a few seconds. Recorded pages are those of the edition as `useBookPages` lays them out, counting only recorded columns; the free layout uses the default geometry (two columns, 50 lines, 19 em), Daniel in the Theodotion form. "Too high" is `BookColumn.overflow`, "set smaller" a line size below the profile.
- In 0.27.6 also: between two side panes the page buttons covered "LXX" and "Sprecher" in the bar below the book. The bar now goes by its own width. Since 0.27.7 its buttons for the text say "De", "א" / "α" and "LXX", and the speakers are only in the popover of their button.
