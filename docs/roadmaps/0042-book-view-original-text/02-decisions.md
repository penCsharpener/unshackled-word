# 0042 · Decisions

## Confirmed by the maintainer (2026-12-27)

- **Same passage per column.** The original replaces the German text; pages and columns keep their borders.
- **A verse that runs over a column border is cut at the mapped word**, by the word links; without a usable link at the same share of the verse. The exact rule is in [03](03-original-pages.md#where-a-verse-is-cut).
- **Reading and word detail** work on original words, more does not ([01](01-goal.md#out-of-scope)).
- **Zoom** by buttons, Ctrl+wheel and pinch, for the German text too.

## Assumptions (not asked, change them here)

- **The left column comes first, also in Hebrew.** Only the text inside a column runs from right to left. Swapping the columns would break the comparison with the German page.
- **The words are those of the panels "Grundtext" and "LXX"**, including Greek words that are not in all main editions, marked as there.
- **The LXX follows the German order of verses.** Where the Greek has another order (Jeremiah), its verses are moved to the German passage, as in the panel. Additions stand after their `AfterHebRefId` verse. Daniel uses the text form chosen in the panel (Theodotion by default).
- **In the New Testament "LXX" is not offered.** On a page or after turning into the New Testament the view shows "Grundtext", and the choice "LXX" comes back in the Old Testament.
- **The chosen text is kept per browser** (`uw.book.text`), the zoom only until the page is reloaded.

## Measurements (2026-12-27)

Simulated for the recorded test pages: 17 em columns, 45 lines, 1.25 em line height. German and Greek were measured with EB Garamond, Hebrew with Noto Serif Hebrew. The breaker was a simple one without hyphens, titles or chapter indents, and it cut verses by share.

| Text | Columns | German lines | Original lines at the same size | Size at which the column is full (smallest / median) |
|---|---|---|---|---|
| Hebrew, Psalms, line height 1.5 em | 10 | 38.4 | 22.8 | 1.25 / 1.31 |
| Hebrew, Psalms, line height 1.75 em | 10 | 38.4 | 22.8 | 1.15 / 1.22 |
| Hebrew, Genesis, line height 1.5 em | 4 | 39.5 | 24.5 | 1.24 / 1.25 |
| LXX, Psalms | 10 | 38.4 | 35.0 | 1.11 / 1.18 |
| LXX, Genesis | 4 | 39.5 | 36.8 | 1.07 / 1.09 |
| Greek, Matthew | 14 | 42.3 | 37.1 | 1.04 / 1.11 |
| Greek, Revelation | 39 | 42.0 | 37.0 | 0.97 / 1.09 |

So Hebrew does not have to be small on the page: it needs about 60 % of the German lines and can be set larger than the German. Zoom is still needed, because on a laptop the whole page is small and points and accents are smaller than any letter.

## Findings

- **51 of the 71 recorded columns begin inside a verse.** The cut is the normal case.
- **Cutting before the word linked to the first German word is not the best use of the links.** At 46 of the 51 borders that word has a link; there the literal rule separates 3.7 % of the links of the verse from their German word, a cut by share 5.8 %, the cut with the fewest separated links 1.8 %. That last one is the rule in [03](03-original-pages.md#where-a-verse-is-cut).
- **Links exist for** 98 % of the German words in the Old Testament and 81 % in the New.
- **The LXX has no links to German words**, and only 30 to Hebrew ones. Its verses are always cut by share.
- **EB Garamond contains polytonic Greek but no Hebrew.** `--font-original` starts with SBL BibLit, which must not be distributed, and falls back to system fonts. Hebrew needs an open font shipped with the app, for the same reason as in [0040](../0040-book-view/02-decisions.md).
- **No endpoint returns the original text of a whole book.** `chapterOriginals` and `lxx/chapter` answer per chapter with much more data per word. The largest book has 21,835 Hebrew words.
- **The database is behind the repo:** `PrintLayoutPages` has 7 pages, `pages.csv` 37.
- **`BookView` thinks in German word indexes** (`anchor`, `onMove`, `onShow`). If original pages keep these indexes as column borders, address, panels, turning and page search need no change.

## Follow-ups (2026-12-27, asked for by the maintainer)

- While the pages show Grundtext or LXX, the tool `original` of the side pane, the study sheet and the dock holds the German verses and is named "Deutsch". The stored panel mode stays `original`.
- Original words on the pages take the speaker colours. An LXX word takes the colour of its linked Hebrew words if they agree, otherwise that of its verse if all German words have one speaker, otherwise none. Additions have none.
