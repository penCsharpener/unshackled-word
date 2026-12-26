# 0041 · Reader

## Colour rule

Pure function `assignSpeakerColors(speakers)` in `lib/bible/speakerColors.ts`. Jesus has his own red. For the others there are **eight colours**:

1. Take the speakers of the chapter in the order of `ColorRank`.
2. The preferred colour of a speaker is `ColorRank mod 8`. If it is free, he gets it.
3. If not, he gets the next free colour after it.
4. If none is free, he gets the neutral mark: normal text colour with a dotted underline.

God has rank 0 and therefore always the first colour, blue. The result depends only on the speakers of the chapter, so it is the same for every reader and in both views.

In the variant "every colour belongs to one of the eight most frequent speakers, the rest take what is free", rarer speakers changed colour much more often (77 % instead of 93 % kept). It is not simpler either.

## Colours

Tokens in `index.css`, with `--color-speaker-*` in `@theme`, proposed in 0041.1f. The chart colours cannot be used: their yellow is unreadable as text. Contrast is measured on `bg` / `surface` / `mark-passage`; at least 4.5:1 is required and checked by a test that reads the tokens.

| Token `--uw-speaker-…` | Light | Contrast | Dark | Contrast |
|---|---|---|---|---|
| `jesus` red | `oklch(0.548 0.185 19)` | 5.24 / 5.39 / 4.65 | `oklch(0.695 0.19 30)` | 6.37 / 5.86 / 4.63 |
| `1` blue (God) | `oklch(0.53 0.18 258)` | 5.25 / 5.40 / 4.66 | `oklch(0.69 0.14 252)` | 6.80 / 6.26 / 4.94 |
| `2` magenta | `oklch(0.412 0.175 340)` | 9.39 / 9.67 / 8.33 | `oklch(0.69 0.13 357)` | 6.36 / 5.86 / 4.63 |
| `3` green | `oklch(0.485 0.12 154)` | 5.87 / 6.04 / 5.21 | `oklch(0.84 0.11 145)` | 11.97 / 11.03 / 8.71 |
| `4` grey violet | `oklch(0.515 0.08 292)` | 5.61 / 5.78 / 4.98 | `oklch(0.68 0.08 294)` | 6.38 / 5.88 / 4.64 |
| `5` brown, gold | `oklch(0.44 0.095 64)` | 7.75 / 7.97 / 6.88 | `oklch(0.82 0.15 81)` | 10.63 / 9.80 / 7.74 |
| `6` teal | `oklch(0.41 0.068 192)` | 8.29 / 8.53 / 7.36 | `oklch(0.67 0.1 183)` | 6.59 / 6.07 / 4.80 |
| `7` purple | `oklch(0.475 0.19 301)` | 7.16 / 7.36 / 6.35 | `oklch(0.8 0.13 315)` | 9.59 / 8.84 / 6.98 |
| `8` olive | `oklch(0.46 0.08 119)` | 6.79 / 6.98 / 6.02 | `oklch(0.85 0.11 104)` | 12.03 / 11.08 / 8.75 |

Smallest colour distance (CIEDE2000, below about 5 hard to tell apart in text; simulation Machado 2009, full severity):

| Pair | Light: normal / deuteranopia / protanopia | Dark |
|---|---|---|
| neighbouring numbers, also 8 and 1 | 32.6 / 17.5 / 22.1 | 39.3 / 18.7 / 16.6 |
| Jesus and any other speaker | 25.3 / 10.5 / 10.3 | 21.3 / 11.9 / 18.6 |
| Jesus and `accent` | 15.7 / 14.4 / 7.6 | 17.2 / 8.3 / 13.8 |
| any two numbers | 14.6 / 5.0 / 5.9 | 13.9 / 6.6 / 5.5 |
| any speaker and the narrator (`fg`) | 26 / 18 / 18 | 22 / 15 / 17 |

Eight colours are therefore enough for normal sight. With red-green blindness neighbours stay apart, but pairs such as 5 and 8 or 1 and 7 do not. Colour is never the only information: the legend and the word detail name the speaker.

## German words

Resolved on the server (`SpeakerTextResolver`, pure), for the chosen level with its own mapping:

1. A German word takes the speaker of the original words it is mapped to. If they differ, the majority decides, then the first.
2. An added word (`ParentPos` in the mapping) takes the speaker of its parent word.
3. Any other word without mapping takes the speaker of the nearest mapped words before and after it in the verse if both agree. At the edge of a verse, the one neighbour decides, together with the last or first word of the adjacent verse.
4. If they do not agree, it has no speaker.

Mapping rows into other verses (0041.5g): where a German word names original words of its own verse, only those count; rows into another verse give a speaker only to a word without any of them. A parent that is none of the loaded words counts as none.

Rule 2 is needed at the borders of a speech. In Matthew 22:15–46, without it 6 of 527 words lose their speaker ("**Des** Kaisers", "wessen Sohn ist **er?**", "**Du sollst den** Herrn"); with it every word is right (checked for the click dummy with speakers set by hand).

Details fixed in 0041.4:

- An added word without a parent takes the speaker of the original word it names (mapping rows with `IsAddedWord` and no `ParentPos`, for example "**Die** Rinder", "bist du **her?**").
- "Mapped words" in rule 3 include added words that got a speaker or the narrator from their parent.
- A verse without any mapped word has no speaker. At the first or last verse of a book the one neighbour decides alone.
- The adjacent verse may belong to the neighbour chapter; its nearest mapped word counts.

## Endpoint

`GET api/speakers/chapter/{bibleBookId}/{chapter}?level=` (public, weak ETag):

- `speakers`: `id`, `key`, `nameDe`, `nameEn`, `colorRank`, ordered by first appearance;
- `german` and `original`: ranges `verse, from, to, speakerId`, plus `alternatives` and `origin` (`source`, `filled`, `own`) where they apply.

Details fixed in 0041.4:

- `speakers` also holds speakers that are only named as alternative (after the others): the legend and the colours count only speakers that have a range.
- `origin` is on every range; `alternatives` (speaker ids) only where the source names one.
- `from`/`to` are `positionInVerse` of `chapterWords` and `position` of `chapterOriginals`. Where STEP has two words at one position, the position has a speaker only if both have the same one.
- Book outside 1–66: 404; chapter or level out of range: 400. Without speaker data the three lists are empty.
- The response is not compressed by the API (under 10 KB for the largest chapters checked).
- Confirmed own tags replace the source, with `origin` `own` and no alternatives; a word set to the narrator has no range. A tag whose word hash no longer matches is not applied.
- `tagVersion` (0041.6) is present while the chapter has confirmed tags; writes send it back.
- Proposed tags are not in this answer. Maintainers see them in the tab "KI-Vorschläge" ([05d](05d-ai-frontend.md)).

## UI

Look and behaviour: [click-dummy.html](click-dummy.html).

- **`ReaderViewMenu` ("Aa")**: three more `menuitemradio` items with `section` "Sprecher": "Aus", "Nur Jesus", "Alle Sprecher", in both views, stored in `uw.reader.speakers` (`lib/bible/speakerSetting.ts`). No new prop.
- **Words** get `data-speaker` (`jesus`, `1` to `8`, `none` for the neutral mark). The colours are CSS rules below `data-speakers="jesus"` or `"all"` on the chapter or the book, so switching renders no word again. Only the colour changes, never weight or spacing, so no line of the book view moves.
- **Word detail**: a line "Sprecher: Petrus" below the form, also in the short view of the sheet, with "unsicher, auch: Gott" below it where alternatives exist. The dot of the colour stands there only when the text shows that colour. A word without a speaker has no line: "Erzähler" would be wrong in a gap. With "Aus" the data is loaded when the first word is opened.
- In the book view a page can show two chapters. Each uses its own colours, so a rare speaker may change colour at the chapter number.

### Legend

Names in the order of first appearance, each with a dot; the names themselves are in `fg`. Below them the attribution and "Die Zuordnung ist eine Deutung." With "Nur Jesus" only Jesus is listed.

| Width | Fließtext | Buch |
|---|---|---|
| 390 | Below the heading, scrolls with the text. Names wrap (2 lines), attribution 2 lines. | Button "Sprecher" at the left of the page bar; opens a popover upwards with names and attribution. |
| 1100 | The same, in one line each. | The same button, with the number of speakers. |
| 1920, 2560 | In the German column, first child of `ReaderColumns` above the reading status; the side columns do not change. | From `laptop` (75rem) the names stand in the bar, the button after them. What does not fit is cut off by whole names; the popover has all. |

- Not sticky: whoever is far down asks the word detail. The strip stays free for search marks.
- The page bar keeps its height in every state, otherwise the size of the pages would change while turning.
- Two visible chapters give one list. A name gets its chapter number ("Sadduzäer (22)") only if its colour differs between them or belongs to two speakers.

| State | Fließtext | Buch |
|---|---|---|
| loading | "Sprecher werden geladen …", one line high; text uncoloured | button without number, `aria-busy` |
| no speaker (or, with "Nur Jesus", not him) | one muted sentence | the sentence in the popover |
| error | `role="alert"` with "Erneut versuchen"; the text stays readable | warning icon in the button, message and retry in the popover |

### Marks on coloured words

| Mark | Text colour |
|---|---|
| passage of a link (`mark-passage`) | speaker |
| open word and its translation group, same or related word, hovered, search hit, chosen for a note, drop target | `fg` |
| underline of TSK links and of the same Strong's number | speaker; the line keeps its own colour and replaces the dotted line of the neutral mark |
| verse numbers, note markers | unchanged, they are no words |

On the strong marks a speaker colour would fall to 3.5:1 in light and 2.0:1 in dark; `fg` has at least 5.1:1. So their CSS rule comes after the speaker rules.

### Components

| Part | Props and task |
|---|---|
| `SpeakerLegend` (new) | `entries` (`key`, `name`, `color`, `chapter?`), `status`, `mode` (`all` / `jesus`), `variant` (`line` / `bar`), `onRetry`; `memo`. The `bar` variant has the button and the popover. |
| `SpeakerName` (new) | `name`, `color?`; dot and name. Used by legend, word detail, editor and review. |
| `BookPageBar` | new prop `start?: ReactNode` for the legend, passed through `BookView` as `barStart`. The navigation stays centred. |
| `WordDetail` | new prop `speaker?: { name, color?, alternatives }`, filled by `WordDetailPanel`. |
| `ReaderWord`, `BookWordButton`, words of `OriginalVerse` | new prop `speakers: SpeakerStore`; each word subscribes to its own colour with `useSyncExternalStore`. |
| `lib/bible/speakers.ts` | `useChapterSpeakers(ref, level, enabled)` and `SpeakerStore` (`colorOf(key)`, `speakerOf(key)`), outside React like `BookMarkStore`. |

### Texts (`bible.speakers.*`)

| Key | de | en |
|---|---|---|
| `menu` | Sprecher | Speakers |
| `off` / `jesus` / `all` | Aus / Nur Jesus / Alle Sprecher | Off / Jesus only / All speakers |
| `legend` | Sprecher in diesem Kapitel | Speakers in this chapter |
| `button` | Sprecher ({{count}}) | Speakers ({{count}}) |
| `inChapter` | {{name}} ({{chapter}}) | {{name}} ({{chapter}}) |
| `source` | Sprecher: <clear>Clear Bible</clear> (CC BY 4.0), ergänzt aus <glyssen>Glyssen</glyssen> (MIT) und eigenen Korrekturen. Die Zuordnung ist eine Deutung. | Speakers: <clear>Clear Bible</clear> (CC BY 4.0), supplemented from <glyssen>Glyssen</glyssen> (MIT) and our own corrections. The attribution is an interpretation. |
| `loading` | Sprecher werden geladen … | Loading speakers … |
| `none` | In diesem Kapitel ist keine wörtliche Rede ausgezeichnet. | No direct speech is marked in this chapter. |
| `noJesus` | In diesem Kapitel ist keine Rede von Jesus ausgezeichnet. | No words of Jesus are marked in this chapter. |
| `error` | Die Sprecher konnten nicht geladen werden. | The speakers could not be loaded. |
| `word` | Sprecher: | Speaker: |
| `uncertain` | unsicher, auch: {{names}} | uncertain, also: {{names}} |

Retry uses `bible.retry`.

## Built in 0041.4f

Running text only. Differences and details:

- `SpeakerLegend` has no `variant` prop and no `chapter` on its entries yet; both belong to the book view (0041.5f), which ignores the setting until then. `speakerOf(key)` and `SpeakerName` without a colour are ready for the word detail.
- The legend lists the speakers that have a German range. The colours count every speaker with a range, German or original, so that "Grundtext" gets the same ones.
- Words under the hover highlight of the syntax panel take `fg` too (`::highlight(syntax-*)`).
- A speaker dot is geometry in `index.css` (`.speaker-dot`), as for `Switch`.

## Built in 0041.5f

Book view, "Grundtext", word detail and About page. Differences and details:

- The word detail always belongs to a German word (an original word opens the detail of its German word), so the line "Sprecher: …" is that of the German word.
- Words that are open but have candidates are not delivered as ranges by the endpoint: they have no line, so "unsicher, auch: …" appears only where a speaker is set and alternatives exist. The backend was not changed.
- Not coloured, superseded for the first three by 0041.5g: the eye panel under a verse (original text of the mapping), syntax and Septuagint words. Still not coloured: with a printed edition, the words of another Bible book on a shared page.
- The study sheet below 80rem colours its "Grundtext" like the chapter.
- The legend in the page bar counts speakers, not entries; the position in the bar is cut with "…" if it does not fit beside the legend button.
- The short sheet grows from 12rem to 17rem while the word has a speaker line, so that the line is seen.

## Built in 0041.5g

"Satzbau", "LXX" and the eye view, with the same `SpeakerStore` as "Grundtext", so "Aus", "Nur Jesus" and "Alle Sprecher", own tags and a save in the editor apply without a reload.

- **Septuagint, computed in the browser:** the LXX answer has the linked Hebrew word ids (`hebrewWordIds`, the proposed ones named apart) and the store has the speaker of every Hebrew word of the chapter, so no field, request or server rule was needed. A word is coloured only when all its linked words are shown with the same speaker. Only confirmed links count, also for maintainers, so the colour is the same for everyone. A link to a word of another chapter gives no colour. The rule in C# (`SpeakerConsistency.Lxx`) serves the report.
- **Satzbau:** hover, focus, selection and the role marks win (`fg` on every `mark-*`, `:focus-visible` added to the rule). The panel used grey text for "no MACULA word": with a shown speaker colour the grey goes, the dotted line, the tooltip and the screen reader text stay (`.syntax-muted`). Chips show the speaker colour when their word is one of the chapter; words of other chapters stay uncoloured.
- **Eye view:** with the colours on it loads `chapterOriginals` (no request with "Aus").
- **Contrast** is now also tested on `surface-muted` (eye panel, chips, Septuagint addition).
- **The seed has hardly any confirmed Septuagint link** (30 of 5,554; only Genesis and Ruth have links at all), so readers see no colour in "LXX" until links are confirmed.

### Consistency check

`SeedDb speaker-check` ([commands](../../claude/commands.md)) on imported data, base level. German words that differ from their linked original words:

| | OT before | OT after | NT before and after |
|---|---|---|---|
| (a) coloured, a linked word shows another speaker or none | 11 | 7 | 1 |
| (b) uncoloured, all linked words have one speaker | 1 | 0 | 0 |
| (c) coloured, no linked word has a speaker | 5 | 5 | 4 |
| uncoloured, linked words disagree | 20 | 24 | 0 |
| coloured German words | 255,004 | 255,001 | 62,560 |

All 42 cases of the first run were judged. Errors, fixed: Exodus 16:34 "So" and three "die" of Joshua 22:30 took a speaker over a mapping row into another verse; Genesis 47:9 "Die" lost it over a parent in another chapter (5 words changed in the whole Bible). Right as they are: added words that follow their parent (Genesis 37:21–27, Mark 5:23, Acts 10:43 and others), ties (rule 1). Left, caused by the data: mapping rows to the first word of Genesis or to other verses (Genesis 31:27, Acts 5:23, Joshua 22:30, 1 Chronicles 28:19 "sprach David", coloured David), source spans that stop short (Job 19:29, Ezekiel 48:18), and Jeremiah 1:13 "Ich sehe", which the source gives to God instead of Jeremiah.

Septuagint (486,313 words): with the confirmed links 0 coloured, 28 narrator, 486,285 without a link. If every proposed link were confirmed: 2,197 coloured, 3,277 narrator, 1 disagreement, 480,838 without a link.
