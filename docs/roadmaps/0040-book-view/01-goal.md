# 0040 · Goal

## What is missing today

People who study with a printed Bible remember a verse by its place: left or right page, inner or outer column, top or bottom. The reader has no places. It is one endless column per chapter, its lines break differently at every window width, and a verse never stands where it stood last time.

The data has no layout either. The Elberfelder 1871 text (31,174 lines, about 723,000 words in the import file) contains no page, column or paragraph marks.

## End state

**Phase A, the book.** The reader can switch from "Fließtext" to "Buch". The German text stands on pages with a fixed number of lines and a fixed column width. The window decides only how much of the book is visible and how large it is, never which word is on which line. A narrow screen shows one page or one column, with the edge of its neighbour still visible.

**Phase B, the printed edition.** Users record where the pages and columns of a real edition begin. The book view then shows the same words on the same page and in the same column as the book on the desk. Pages nobody has recorded yet are estimated from the recorded ones. `p1100` in the search opens page 1100.

## Out of scope

- Section headings, in the data, the form and the import. They belong to the publisher.
- Exact line breaks of a printed edition. Only page starts, column starts and paragraphs are recorded; lines inside a column are computed.
- Splitting words at the end of a line.
- Footnotes, maps, introductions and pictures of a printed edition.
- Any change to the Elb1871 text.

## Deferred

- The chosen edition stored in the account. It is remembered per browser first.
- Different column counts within one edition (for example poetry set in one column).
- Printing or PDF export.
