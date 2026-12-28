# 0044 · Rendering

## Technique

| Option | For | Against |
|---|---|---|
| Elements around runs of words | Simple CSS, `box-decoration-break` closes or opens boxes at line ends | Overlapping tags cannot be nested; every change rebuilds the words; borders and padding take room, so book lines move; no contour over several lines |
| CSS per word (as speaker colours) | Fits today's `data-speaker`, cheap | Gaps between words, no brackets at run ends, no contour, no second underline |
| CSS Custom Highlight API | No extra elements, ranges may overlap | Only colour, background and text decoration: no box, circle, brackets, margin line |
| **Surface behind the text (SVG)** | Draws every mark, any overlap, never moves text, words do not render | Must measure the words and measure again when lines change |

**Decision: SVG surface behind the text**, `ColorTagLayer`, one per verse in "Fließtext" and one per column in the book. One technique for all marks is less code than two. Bold and italic are the exception: they belong to the letters.

- It lies behind the words, so the marks of an opened, hovered or found word stay on top, and clicks reach the words. `aria-hidden`, no pointer events.
- Words are found by `data-word-key` (German) and their id (original); the rectangles come from `Range.getClientRects()`, relative to the surface.
- `lib/bible/colorShapes.ts` (pure): rectangles per run and line in, shapes out. All geometry is tested there, because jsdom has no layout.
- In "Fließtext" a surface measures only near the viewport (`IntersectionObserver`) and again on a size change (`ResizeObserver`), a loaded font, and changed children of the verse. The last is needed: an arriving note marker can move words without changing the height.
- In the book, lines are fixed. Lengths are stored in em, so zooming measures nothing.
- Colours are classes from tokens, positions are SVG attributes. No inline styles.

## Marks

Run = neighbouring shown words of one tag. For bulk tags every source word is its own run; only background and underline of equal style join up.

| Mark | One line | Over several lines |
|---|---|---|
| Background | From the first to the last word, spaces included, as high as the line | Every line filled, without gaps between them |
| Underline, dotted underline | Through the spaces, below the letters | On every line |
| Brackets | Square, drawn in the space before the first and after the last word | Only at the beginning and the end of the run |
| Quotation marks | Small raised strokes in the same place, single or double | The same |
| Box | Rectangle | One outline around the shape of the passage ([below](#outline-over-lines-columns-and-pages)) |
| Circle | Rounded outline | The same outline with round corners |
| Margin line | Beside every line that holds a word of the run | Continuous. Place: [02](02-decisions.md#decided-by-the-maintainer-2026-12-28). In the book it runs between the text and the verse numbers, in Hebrew too on the side of the column, not of the script |
| Bold, italic | The letters | – |

- **Nothing takes room.** Brackets and quotation marks must fit into a word space (about 0.25 em). At the beginning of a line they stand slightly in the margin.
- **Bold** is a thin outline of the letters (`-webkit-text-stroke`), **italic** a slant by the browser: both should leave widths alone, so no book line moves. 0044.3g checks it in three browsers. In Hebrew the slant is left out if the click dummy shows it to be unreadable.
- Right to left: beginning and end follow the direction of the column.

### Outline over lines, columns and pages

Model: the green outline in the maintainer's Bible (John 14:9). It starts in the middle of a line at "Wer", steps down to the left edge on the next line, runs along both column edges and has no bottom line, because the passage goes on on the next page.

- **Shape:** the first line begins at the first word, the last line ends at the last word, everything between reaches both edges of the column, also where the text is ragged. So the outline has at most eight corners and no lines between the rows. Beside a large chapter number the edge follows the indent.
- **Two lines whose parts do not overlap** (end of one line, beginning of the next): two shapes, each open towards the break.
- **The passage goes on after this column:** no bottom line, the side lines run to the lower edge of the last line. **It began before this column:** no top line, the side lines start at the upper edge of the first line. A column in the middle of a long passage has only the two side lines.
- This holds for every column border of the book: left to right column, page to page, and to a page that is not on screen. Whether it goes on is read from the words of the run and those of the column, not from what is visible, so turning pages or showing a single column changes nothing.
- Printed editions and the free layout behave the same. For original text the original words of the column count, because a verse can be cut there (roadmap 0042).
- **Empty lines** between paragraphs lie inside the outline.
- **"Fließtext"** has no pages, but one surface per verse. Between two verses the sides are drawn on through the gap. Where an opened tool or editor stands between them, the outline is open there as at a page break. Backgrounds and margin lines follow the same rule.
- Brackets and quotation marks stand only at the true beginning and end, never at a break.

## Several tags on one word

| Kind | Rule |
|---|---|
| Backgrounds | Two share the height: the longer run above, the shorter below. From the third on only the legend in the word detail names them. |
| Underlines, solid and dotted | Lanes below each other, longest run nearest to the letters. Two lanes in the book, three in "Fließtext" |
| Brackets, quotation marks, boxes, circles | The longer run outside, each inner one 0.08 em smaller |
| Margin lines | Up to three beside each other |
| Bold, italic | Once |

Equal length: the older tag counts as longer. The rule depends only on the tags, so every reader sees the same.

## Colours

Tokens `--uw-tag-<colour>-fill` and `--uw-tag-<colour>-line` for the ten names of [04](04-model.md#styles), light only. `--uw-tag-ai` and `--uw-tag-ok` exist already and stay.

A test like `speakerColors.test.ts` reads them: text and accent colour on every fill at least 4.5:1, every line colour on the page and on every fill at least 3:1. "Dunkelgrün" is the line tone of `green`. The final values are chosen in the click dummy.

## Light-only text

While a layer is on, every surface that shows tags has `data-theme="light"`; the app keeps its own theme.

1. **CSS:** split the light block of `index.css`: colours into `:root, [data-theme="light"]`, sizes such as `--app-header-h` stay in `:root`. Otherwise the island would reset the header height.
2. Replace the 198 lines with `var(--color-…)` outside `@theme` by `var(--uw-…)` ([02](02-decisions.md#findings-in-the-code)). Tailwind classes need no change, `@theme inline` already points to `--uw-…`.
3. **"Fließtext":** a sheet (`.reader-sheet`, absolute, `grid-column: main`) lies behind all verse rows, `.verse-main` gets the light theme. Tools shown below a verse on narrow screens, the eye view and the verse editors stand on the sheet and are light too.
4. **"Buch":** `.book-strip` gets it, so the pages are light and the area around them stays dark.
5. **Side panels** are light while their tool shows tags: Grundtext, LXX, and "Deutsch" beside the book. In "Fließtext" their content stands in the verse rows, so each such column gets its own sheet; in the book it is the list below the tabs, on narrow screens the content of `StudySheet`. With Satzbau, Verweise or Ähnlich the panel keeps the app theme. Changing the tool changes sheet and attribute together.
6. **Samples of styles** (legend, style choice, word detail, layer pages, dialogs) stand on a small light area of their own, because the colours have no dark variant.
7. Everything else keeps the app theme: header, heading, tabs, page bar, menus, word detail, dialogs. What opens inside the text (selection popup) is light.

If the app is light already, nothing changes. Switching the layer off removes sheets and attributes without rendering a word.
