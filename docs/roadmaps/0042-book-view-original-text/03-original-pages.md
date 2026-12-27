# 0042 · Original pages

## Principle

The German pages are laid out first, as today. Each of their columns has a word range `start`–`end`. This range is translated into a range of original words, and only these are broken into lines. The free layout, recorded and estimated pages therefore need no separate paths.

```
German words + edition ──layoutBook / layoutColumns──▶ pages (German word ranges)
                                                          │ cut per border
original text of the book ────────────────────────────────┴──▶ layoutOriginal ──▶ same pages, original lines
```

## Endpoint

`GET api/originalText/{BibleBookId}?text=original|lxx&form=og|th`, public, with the ETag and compression of `bookText` (`Endpoints/Elberfelder/GetBookText`). `text=lxx` for books 40–66 answers 400. `form` only matters for Daniel.

Per verse, in German order (`HebRefId`):

| Field | Content |
|---|---|
| `hebRefId` | Elb1871 verse; verse mapping through `IVerseCountingMapProvider`, as in `ChapterOriginalsService` (Psalm titles) |
| `ids`, `words` | id and text per word: `StepHebrewWords`, `StepGreekWords` or `LxxWords` |
| `partial` | indexes of Greek words that are not in all main editions; omitted if there are none |
| `links` | pairs of German `PositionInVerse` and index in `words`; omitted for the LXX |
| `additions` | LXX only: per unit label, ids and words of additions after this verse, or before it (`before`, only Esther 1:1) |

A German verse without original text is present with empty `words`. Links use Elb1871 positions; revised verses reach them through `BookWord.position`.

## Where a verse is cut

`cutOriginal(verse, germanPosition)`, pure, in `lib/bible/originalPages.ts`:

1. A border before the first word of a verse cuts nothing: the verse starts in the new column.
2. For every possible place in the original verse, count the links it separates: German word before the border and original word after it, or the reverse.
3. Take the place with the fewest. Among equals take the one nearest to the German share of the verse.
4. Without links (LXX, unlinked verses) take the share, rounded to a word.
5. Cuts within one verse never go backwards.

A Hebrew word is never separated from the following one after a maqaf (`־`): the cut moves before the group.

Additions of the LXX belong to the column in which their verse ends; those before the verse (Esther 1:1) to the column in which it begins, after its number.

## Lines

`layoutOriginal` reuses `breakLines` from `bookLayout.ts`. New is a text profile instead of constants:

| Profile | Font | Size to the German | Line height in own em | Lines in a 45-line column |
|---|---|---|---|---|
| Greek, LXX | EB Garamond | 1.0 | 1.25 | 45 |
| Hebrew | open Hebrew font (0042.1f) | 1.2 | 1.5 | 31 |

- One size per script for all pages, so that pages look alike. If a column does not fit, both columns of its page are set smaller by the same step, down to 0.85 of the profile size, so that a page looks even; not tighter: letter spacing would disturb points and accents. If that is not enough, the page gets higher, like a German column that is too long.
- A column that is not full ends early. Nothing is stretched.
- Words are not hyphenated. After a maqaf a line may break; without a break no space is drawn there.
- Paragraphs, empty lines, "verse per line", chapter numbers and their place come from the edition or the free layout, as in German. A paragraph inside a verse uses the same cut rule.
- The book title stays German. The asterisk between verses stays.
- The verse number stands beside the line with the first original word of the verse. A verse without text shows its number in muted style with "–", so that a gap in the LXX is not mistaken for a loading error. At most two verses begin in one line of the original text: more numbers do not fit into the margin (1 Samuel 17:12–31).

`BookPageLayout` keeps `start` and `end` as German indexes. The items of a line point to original words, so `lineTop` and `BookPageContent` get the verse of a line instead of guessing it from the item index.

## Right to left

`BookPage` sets `lang` (`he`, `grc`) and `dir` per column. In `index.css` the line indent becomes a logical property, and the chapter number stands at the start of the line. Margins with verse numbers stay on the outer side of the page. The page head, page bar and arrow keys do not change direction.

## Font

The Hebrew font must be licensed under the OFL, contain points **and** cantillation accents, and draw both correctly placed. Candidates: Ezra SIL, Noto Serif Hebrew, Taamey Frank CLM (check its licence first). It is loaded only when Hebrew is shown, before anything is measured, through `loadBookFont`. The licence file goes to `public/licenses`.

## Switch and clicks

- Three choices (Deutsch, Grundtext, LXX) in the page bar of the book view. On a phone they move into `ReaderViewMenu`. Key `t` goes to the next text (`g` is taken: next side tool).
- Switching keeps the active word, the page and the zoom.
- A click on an original word does what it does in the side panel "Grundtext" or "LXX": a linked word opens the detail of its German word, any other its own entry, in a card above or below the word that never covers it. The clicked word is marked on the page. Dragging the zoomed page opens no word.
- Ticking verses by their number keeps working. Note markers, search marks and speaker colours are not drawn; the search bar says that its marks are only visible in German.
- A failed or slow answer leaves the German page on screen with a notice and a retry button, never an empty book.
