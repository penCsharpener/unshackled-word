# 0047 · Notes on books

Draft: [click-dummy-notes.html](click-dummy-notes.html). Table and keys: [04-data-model.md](04-data-model.md). Endpoints: [06-api.md](06-api.md).

## Reference

| Field | Rule |
|---|---|
| Seite | optional, 1 to 10,000 |
| Bis Seite | optional, only with a page, after it |
| Zeile | optional, only with a page, 1 to 200; counted on the first page |

- Written as "S. 34", "S. 34, Z. 12", "S. 34–36", "S. 34, Z. 12 bis S. 36", or "Zum ganzen Buch". One function builds this text for the page and the same rules build it on the server for the download.
- **Order:** notes without a page first, then by page, line (without a line first), last page, time of creation.
- A page outside the book shows "Das Buch hat in der Bibliothek die Seiten 1 bis 300." and can be saved.
- The page field starts empty. A guess from the last entry would sooner or later store a wrong reference.

## On the book page

- Card "Meine Notizen" in the first column, after the entries. Below `lg`, where that is far down, a second button "Notiz schreiben" stands in the head of the page. The card is there for every book, also when it was never started or is finished.
- Each row: reference, excerpt (`noteExcerpt`), date. A tap opens the note in place with `NoteView`; only one is open at a time. "Bearbeiten" stands in the open note.
- "Notiz schreiben" and "Bearbeiten" open a `Dialog` (full screen below 48rem) with the reference in one row, `NoteEditor` below it and the actions at the bottom. The focus starts in "Seite", for an existing note in the text.
- The editor shows formatted text while typing and can switch to Markdown, so there is no separate preview.
- With unsaved text the dialog does not close by Esc or a tap outside; "Abbrechen" asks first.
- 409 `noteChanged`: the text stays in the editor, the message offers "Als neue Notiz speichern".
- Empty: one sentence on what notes are for, and the button.
- Markdown the editor does not know (a table, a picture from an imported file) is shown as plain text, never as an empty card.

**Rendering:** the list holds the notes, the dialog holds the draft. Typing renders no row; opening a row renders only the two rows concerned.

## "Meine Bücher"

Last group "Nur Notizen": title, authors, number of notes, link to the book page. `RemoveReading` says that the notes stay, `DeleteBook` names notes as a reason for "in use".

## Download

`BookNotesMarkdown`, a pure function: book and notes in, text out.

```markdown
# Grundriss der Glaubenslehre

Ein Beispielbuch

- Autoren: Muster, Johann
- Verlag: Beispielverlag, 2019, 2. Auflage
- ISBN: 9780000000002

## Zum ganzen Buch

Guter Überblick, Register am Ende.

## S. 34, Z. 12

Vergleiche Röm 8,28.
```

- Headings follow `language` (`de`, `en`), the notes are written as stored, without the links to the reader. Markdown characters in title, names and publisher are escaped.
- UTF-8, LF, no date in it: two downloads of the same notes are equal.
- File name `notizen-grundriss-der-glaubenslehre.md` (`notes-…` in English): lower case, ä to ae, everything else to dashes, at most 60 characters; `notizen-buch.md` if nothing is left, for example with a Greek title.
