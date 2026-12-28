# 0044 · Decisions

## Decided by the maintainer (2026-12-28)

- **The product is an editor for one's own colour codes and a view that shows them. No finished colour code is shipped**, no default style, rule or legend. Grey names, green angels and yellow numerals were examples.
- Colour tags live in **layers**. Everybody can see and switch on a layer, **one at a time**. Only its creator edits or extends it. Every signed-in user may create layers.
- A maintainer picks the layers for the seed export.
- Tags are stored on source words, made by selecting German text, and shown wherever a word is linked.
- **Two ways to tag:** in the reader, and by Strong's number as bulk tagging.
- Colours are light mode only. **Every surface that shows tags is light**, also a side panel; the rest of the app keeps its theme.
- Reader and book view, including the original text.
- Whether tags can be spans was to be investigated: [03](03-span-investigation.md).
- **Box over several lines:** one outline that follows the shape of the passage. Where the passage goes on in the next page or column, that side stays open, also between the two columns of one page ([06](06-rendering.md#outline-over-lines-columns-and-pages)).
- **"Gott", "Herr", "Jahwe", "Christus" and "Jesus" are not in the word class of proper names**; they are far too common. Tagging them by hand or by Strong's number stays possible.
- **Ordinals are numerals** ("erster", "zweiter"): a word class beside the cardinals.
- **Speaker colours and tags are separate views**, never together.
- A maintainer may hide a layer of somebody else, but not edit it.
- **Margin line:** in "Fließtext" at the right edge of the German column. In the book always in the left margin for a left column and in the right margin for a right one.
- Copying layers comes in a later iteration.

## Decided in this plan

- **A reader tag is a set of source words that belong together, plus corrections for German words.** Not a source interval. Reasons: [03](03-span-investigation.md#recommended-model).
- **Word classes are only targets of a rule.** Whoever wants them coloured picks them and gives them a style.
- **A bulk tag is a rule, resolved when a chapter is read**, not one row per occurrence. Reasons: [04](04-model.md#why-a-rule-and-not-rows).
- **Marks are drawn on a surface behind the text**, not with elements around words. Reasons: [06](06-rendering.md#technique).

## Assumptions (not asked, change them here)

- **CC0:** whoever creates a layer confirms in the form that it is public and CC0. Without this there is no layer, so every layer may be exported. The seed names no author.
- **Imported layers have no owner** and are read-only for everybody. A later import replaces them.
- **Hiding a layer** needs a reason and is written to the admin log. It is needed because names and descriptions are public text that nobody reviews.
- **Author name:** shown to signed-in users only.
- **Tools that show no tags** (Satzbau, Verweise, Ähnlich) keep the app theme, also beside a light column.
- A reader tag stays within one chapter. It may cross verses.
- **Version and migration:** the first commit bumps to the next free minor version, migration `0088` (0043 plans `0087`), or the next free one.

## Findings in the code

- `SpeakerWordTags` (0083) addresses STEP words by `LxxRefId`, `Position`, `Occurrence` and `WordHash`, so tags survive a STEP import. The same key is used here.
- `SpeakerTextResolver` already does "own link, then parent word, then agreeing neighbours" for German words. The projection here follows it, but keeps the identity of the span.
- `useNoteSelection` has selecting by mouse, Shift-click and long press for both views. It is reused, not copied.
- **The centre is not one element in "Fließtext".** Each `VerseRow` spans all columns; only its `.verse-main` lies in the middle. Setting a theme on the rows gives stripes, so a sheet behind the column is needed ([06](06-rendering.md#light-only-text)). The same holds for the side columns, whose content stands in the verse rows (`VerseSide`).
- **A light island does not work with today's CSS.** The light colours stand in the same `:root` block as `--app-header-h`, and `index.css` uses `var(--color-…)` in 198 lines outside `@theme`. Those values are computed at `:root` and would stay dark inside the island.
- `BookColumn` has `start` and `end` as word indexes, so the book knows whether a passage goes on after a column. A word is only broken between two lines of the same column, never over a page.
- `data-margin` of a book column already follows the margin rule above: left and right column, or with one column per page the side of the page.
- EB Garamond is shipped in 400 and 600, without italics. Real bold or italic would change word widths and move lines in the book.
- The dev database holds 30 confirmed links between Septuagint and Hebrew for 486,313 words. **The Septuagint shows practically no tags until roadmap [0043](../0043-lxx-equivalents/05-tasks.md) (0043.5) is done.**
- The dev database has no revised verses, so nothing about other levels could be measured.
