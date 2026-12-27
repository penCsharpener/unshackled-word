# 0042 · Zoom

100 % is the size the book view chooses today (`bookFontSize`). The zoom multiplies `--book-font-size` after the stage has been chosen, so it changes neither lines nor the number of visible pages.

| Input | Effect |
|---|---|
| Buttons `−`, `+` and the percentage in the page bar | Steps 100, 125, 150, 200, 250, 300 %; a click on the percentage goes back to 100 % |
| `+`, `-`, `0` | The same |
| Ctrl+wheel (also trackpad pinch) over the page | Continuous, 100 to 300 %, around the pointer |
| Pinch on a touch screen | Continuous, 100 to 300 %, around the fingers |

- **Panning:** `.book-area` scrolls in both directions while zoomed. Wheel and one finger pan. The mouse can drag the page from its margins, in the original text also from the words; in the German text dragging over words keeps selecting them for a note.
- **Turning while zoomed:** by buttons and arrow keys at once; the page keys scroll down the page first and turn at its end. Wheel and swipes never turn, not even at the end. After turning, the view starts at the top of the page on its outer edge; for a column stage at the top of that column.
- **At 100 %** wheel, swipes and `touch-action` behave exactly as today.
- **Active word:** `reveal` scrolls in both directions, so stepping through words and page search keep the word visible.
- **Browser zoom** stays available: Ctrl with `+`/`-` is not touched, and Ctrl+wheel outside the page neither.
- **Rendering:** the zoom is a CSS property. A pinch must not render words again; a render-count test guards this.
- The zoom survives turning and switching the text and goes back to 100 % when the stage changes or the page is reloaded.
