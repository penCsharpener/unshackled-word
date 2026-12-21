# 0039 · Word detail

## Selecting replaces pinning

- A click selects a word and opens the fly-out. The next click selects another word in place, a click on the same word or `Esc` closes it. A click on empty space does nothing.
- `‹` and `›` in the fly-out and the arrow keys step through the words, also into the next verse. If the word leaves the screen, the window scrolls just far enough.
- **"Zuletzt"** holds the last three words as chips, so two words can be compared by going back and forth. Not in the mobile sheet.
- Hovering shows a small `WordTipCard` with original, lemma and form. The large hover card in the margin, the header and the footer is gone.
- Other words of the chapter with the same Strong's number are underlined; the words of the same original word get the selection colour, also in the left column.
- A click on an original word in Grundtext or Satzbau selects the German word it is mapped to. A word without mapping keeps its tooltip and does nothing else.

Dragging, Shift + click and long press keep selecting words for notes (0023). A plain click after a drag must not open the fly-out.

## Content, in this order

1. Reference, note button, close
2. Original word, transliteration, German word, step buttons
3. Meaning in this place (`contextGloss`), then the general gloss if it differs
4. Part of speech in bold, then the form; the stem for Hebrew verbs
5. How the Elberfelder translates the word: up to four renderings with bars
6. "Alle N Stellen" and "Alle Formen"
7. Lexicon, collapsed, with the links of 0019
8. Mapping line: AI suggestion or confirmed, by whom and when, "Zuordnung bearbeiten" for logged-in users
9. Attribution

Kept from today and placed after 4 where they apply: phrase ("gehört zu"), word part, shared originals, morphemes, editions, revision note, more than one reading. Words without an original show only why ("vom Übersetzer ergänzt zu …").

The cross references leave the word detail. They have their own tab.

The content is one component, `WordDetail`, without position or size. From a container width of 36rem it uses two columns: 2 to 4 left, 5 to 9 right. That happens over the left column at 1440 px.

## Mobile sheet

- **Peek**, about 11rem high: rows 2 to 4 with step, expand and close buttons.
- **Expanded**, 62 % of the height: tabs of all tools, "Wort" first.
- Opening scrolls the text so that the selected word stays above the sheet.
- Not modal: the text above can still be read, scrolled and tapped.
