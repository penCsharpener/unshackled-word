# 0042 · Goal

## Missing today

The book view (roadmap [0040](../0040-book-view/index.md)) lays out German text only. The original text and the LXX stand in a side panel, verse by verse, so nobody can see how a printed page would look in Hebrew or Greek. The text can also not be enlarged: its size follows from the window, and the page on screen is as large as it gets.

## End state

- One switch in the book view changes the text of the page: **Deutsch**, **Grundtext** (Hebrew/Aramaic or Greek) or **LXX** (Old Testament only).
- Every column holds the original of exactly the passage its German column holds. Page 592 stays page 592, and switching back and forth compares the same page. This works with a printed edition, with estimated pages and in the free layout.
- Hebrew is set larger than the German and runs from right to left.
- A click on an original word opens the same detail as in the side panel. Verse numbers, side panels, turning, page search and the address work as before.
- The page can be zoomed up to 300 % in all three texts. Zooming never moves a word to another line.

Test pages are Psalms 1–11 (pages 591–596), Matthew 1–7 (997–1004), Revelation (1289–1308) and Genesis 1–3 (1–3), all in `assets/seed/print-layouts/`.

## Out of scope

- Notes and search marks on original words. They are anchored to German words and stay in the German text.
- Speaker colours on original words and German in the left pane were added later (2026-12-27, [02-decisions.md](02-decisions.md)).
- Recording pages of a printed Hebrew or Greek Bible. Editions keep recording German words only.
- German and original side by side on facing pages.
- Choosing a Greek NT edition for the page.
- The original text in the page editor ("Seite erfassen") and its preview.
- Any change to the lines of the German text.
