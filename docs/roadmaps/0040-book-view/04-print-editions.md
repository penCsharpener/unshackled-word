# 0040 · Printed editions (phase B)

Draft: [click-dummy.html](click-dummy.html), screens "Druckausgaben", "Seite erfassen" and "Vorschläge". Switch the role at the top right. The names and ISBNs there are examples.

## Data model (next free migration, 0076 today)

```
PrintLayouts 1 ── n PrintLayoutIsbns
     │
     ├── n PrintLayoutPages      one row per recorded page
     ├── n PrintLayoutColumns    first word of a column
     ├── n PrintLayoutBreaks     new paragraph before a word
     ├── n PrintLayoutProposals  suggested state of one page
     └── n PrintLayoutAudit      append-only
```

| Table | Columns |
|---|---|
| `PrintLayouts` | `Id`, `Name varchar(120)`, `FirstPage`, `LastPage`, `ColumnsPerPage` (1, 2), `LinesPerColumn`, `ColumnWidthEm numeric(4,1)`, `VersePerLine bool`, `BookStart` (`continuous` default, `newPage` = left or right, `newLeftPage`, `newRightPage`), `EvenPagesLeft bool` (default true), `OpenEstimatedPages bool` (default false), `ChapterInMargin bool`, `IndentParagraphs bool`, `VersePerLineChapters text` (migration 0080), `State` (`proposed`, `active`, `rejected`), `CreatedByUserId`, `UpdatedAt` |
| `PrintLayoutIsbns` | `Isbn13 char(13)` as key, `PrintLayoutId`. An ISBN belongs to one edition; an edition has any number |
| `PrintLayoutPages` | `PrintLayoutId`, `Page`, `LineCount NULL` (only for a page that ends early), `UpdatedAt`, `UpdatedByUserId` |
| `PrintLayoutColumns` | `PrintLayoutId`, `Page`, `Column` (1, 2), `StartHebRefId`, `StartPosition`, `QuotedWord` |
| `PrintLayoutBreaks` | `PrintLayoutId`, `HebRefId`, `Position`, `EmptyLinesBefore` (0–6), `QuotedWord` |
| `PrintLayoutProposals` | the pattern of `TskCurationProposals`: `PrintLayoutId`, `Page`, `Desired jsonb`, `BaseUpdatedAt`, `State`, author, decision, reason. One pending row per user, edition and page |
| `PrintLayoutAudit` | `PrintLayoutId`, `Page`, `Before jsonb`, `After jsonb`, `UserId`, `At`, `Source` (`edit`, `proposal`, `import`) |

`FirstPage` is the page of Genesis 1:1, `LastPage` the page of Revelation 22:21. ISBN-10 is converted, the check digit is validated. Column starts must grow with page and column; the save endpoint checks this against the neighbours.

**The unit of editing is one page:** its column starts, the paragraphs between its first word and the first word of the next page, and its line count. If the editor also sets the start of the next page, that is saved with it.

## Chapters, paragraphs and verses

- `ChapterInMargin`: chapter numbers stand in the margin, 1.3 em high, one line. Otherwise they stand in the text over two lines.
- `IndentParagraphs`: the first line of a recorded paragraph is indented by 1 em. The first line of a chapter is not.
- `VersePerLineChapters`: chapters in which every verse starts a new line although `VersePerLine` is off, for psalms, songs and proverbs. Stored as sorted ranges of `book * 1000 + chapter` (`19001-19150 20010-20029`, `PrintChapterRanges`), typed in the form as "Ps; Spr 10–29".

The free layout has the chapter numbers in the margin and the verses of the open chapter as settings of the "Aa" menu, per browser. It has no paragraphs, so no indent.

## Unrecorded pages

`GET api/printLayouts/{id}/columns` returns the start of **every** column with `estimated: true|false`. The server computes it, because it needs the character counts of the whole Bible:

1. Between two recorded columns the characters are divided evenly.
2. After the last and before the first recorded column, the average number of characters per recorded column applies. The numbers are rescaled so that the text still starts on `FirstPage` and ends on `LastPage`.
3. Without any recorded page, the whole text is divided evenly from `FirstPage` to `LastPage`.

An edition with 1,300 pages gives 2,600 entries. The answer is cached until the edition changes. With `BookStart` other than `continuous`, the estimate starts each Bible book on a new (left, right) page and spreads the text over the remaining columns. The page bar and the search say "geschätzt" or "erfasst".

## Fitting a column

The recorded words must fit in the given lines although our font differs from the printed one:

1. Break the lines normally. If they fit, done. A shorter column stays shorter.
2. Otherwise tighten the letter spacing in steps of 0.004 em, down to −0.036 em at most.
3. If it still does not fit, the column shows the extra lines below the text area, and the editor warns "3 Zeilen zu lang". Words are never dropped or moved to another column.

A page that ends early has a `LineCount`. It applies to both columns: the end of the second column is the end of the page.

## Editor "Seite erfassen" (`/edit/print-layouts/:id/:page`)

- The user enters the page number they see in their book. The text opens at the recorded or estimated start.
- Choose what to set, then click the word: left column, right column, next page, paragraph. After a click the choice moves on. The first page takes three clicks, every following one two, because its left column is already set.
- The digits 1 to 4 choose the same: 1 left column (or the page), 2 right column, 3 next page, 4 paragraph. A digit keeps its meaning where one of them is missing, is shown on its button (not on touch screens), and does nothing while typing in a field or a list, or while a dialog or menu is open.
- `+` and `-` open the next and the previous page, like the buttons beside the page number, under the same conditions as the digits. Unsaved clicks are asked about; the focus then stands in the text.
- For a paragraph, 0 to 6 empty lines before it can be given.
- "Every verse on a new line" puts a paragraph before every verse of the page that has none, except the first of a chapter; the user then removes those that are too many. It needs the start of this and the next page to be recorded or set, because the server refuses paragraphs outside the page. Unsaved paragraphs that a moved start leaves outside are dropped.
- The preview shows the page as readers will see it, with the line count per column. Between the columns (beside a single one) every line has its number, so the lines of a page that ends early can be read off. Title and empty lines count, as in `LineCount`; the lines of a title at the top of the page stay without a number, so the text below it begins with 5. The previews of suggestions have the numbers too, the reader does not.
- Saving and undoing stand in the bar with the choice, which stays in sight while the text is scrolled.
- Maintainers save directly. Others send a suggestion and see their own pending state.

## Page search

`p1100`, `S. 1100` and `S 1100` are recognised if an edition is chosen. A recorded page opens with Enter. An estimated page is offered as "etwa ab Phil 3,2" and opens only on a click, unless the edition has `OpenEstimatedPages` set; then Enter opens it too, still labelled "geschätzt". Without an edition the search says where to choose one.

## Seed

Active editions are part of the CC0 seed (`assets/seed/print-layouts`). `PrintLayouts."SeedKey"` identifies an edition across installations; what was saved locally is never overwritten by an import. Files and rules: [seed-manifest.md](../../seed-manifest.md#printed-editions-printlayouts).

## Endpoints

| Route | Access |
|---|---|
| `GET api/printLayouts`, `GET .../{id}`, `GET .../{id}/columns` | public, active editions only |
| `POST api/printLayouts` | logged-in (`proposed`), maintainer (`active`) |
| `PUT api/printLayouts/{id}`, `DELETE` | maintainer; the author while it is `proposed` |
| `PUT api/printLayouts/{id}/pages/{page}` | maintainer: saved; others: suggestion |
| `GET api/maintainer/print-layout-proposals`, `POST .../{id}/accept`, `POST .../{id}/reject` | maintainer |

New components, approved by the maintainer on 2026-12-25: `PrintPageEditor`, `PrintLayoutForm`. The review page reuses `ChangeReviewList` if it fits.
