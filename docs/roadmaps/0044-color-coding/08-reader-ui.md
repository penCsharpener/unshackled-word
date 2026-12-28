# 0044 · Reader

Shows the layer a reader has chosen, and is the first way to tag. Styles and rules are made in the [editor](07-editor.md).

## Switching on

- `ReaderViewMenu` ("Aa"), section "Farben", one choice: "Aus", "Nur Jesus", "Alle Sprecher", "Farbebene". Speakers and a layer are separate views, so choosing one switches the other off.
- With "Farbebene" chosen: a `Select` with the layers (own ones first) and the link "Farbebenen verwalten". Stored per device in `uw.reader.colorLayer`. If there is no layer at all, only the link "Farbebene anlegen" stands there.
- The word detail still names the speaker, without the colour dot.
- A layer that was deleted or hidden: back to "Aus", with a `Toast`.

## Legend

The place of `SpeakerLegend`: below the heading in "Fließtext", in the page bar of the book. Name of the layer, then every style **that occurs in the chapter**, as a sample word in its look with the meaning its creator wrote. States loading, nothing in this chapter, error with retry.

The word detail gets a line per tag, "Farbe:" with the meaning, and "alle Vorkommen" for a rule. It helps people who cannot tell the colours apart, and is the way to change a tag.

## Tagging

1. Select German words as for a note: drag, Shift-click, or on touch a long press on the first word and a tap on the last (`useNoteSelection`).
2. The popup under the selection has "Farbe" beside "Notiz", for signed-in users.
3. "Farbe" opens the styles of the active own layer as samples. One click saves; the last style comes first. Below them "Neuer Stil …", the form of the editor in a dialog.
4. No own layer active: the popup offers the own layers and "Neue Ebene …", and switches the chosen one on.

A selection over several verses becomes a verse range for notes; for colours it stays exact to the word. In the book it ends at the chapter.

If the tag looks different from the selection at another level or in the original text, nothing is asked. That is normal ([03](03-span-investigation.md#discontiguous-results)).

**Changing and removing:** click a tagged word, then the line in the word detail: "Stil ändern", "Entfernen"; for a rule "Nur hier nicht" and "Regel bearbeiten". Removing offers "Rückgängig" in a `Toast`.

**With Grundtext or LXX on the pages** tags are shown, but selecting stays German: in the side pane "Deutsch", or after switching the text.

**Touch:** below 80rem the styles open as a bottom sheet in the style of `StudySheet`, with rows at least 44 px high. The text stays visible above it, and the selection is scrolled clear of the sheet.

**Keyboard:** Shift+Enter on a word sets the first and the last word; the popup takes the focus and Escape returns it.

## Rendering rules

- `ColorTagStore` outside React, like `SpeakerStore`. Each `ColorTagLayer` subscribes to the tags of its verse or column; words subscribe only to bold and italic.
- Selecting, choosing a style and opening the popup renders neither page nor words.
- Switching a layer on or off renders the surfaces and the words with bold or italic, no others. A new tag renders the surfaces it touches.
- Render-count tests: switching, a new tag, a selection, in both views; hovering a word with a layer on.
