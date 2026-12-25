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

New tokens `--uw-speaker-jesus`, `--uw-speaker-1` … `--uw-speaker-8` and their `--color-speaker-*`, each for light and dark. The chart colours cannot be used: their yellow is unreadable as text. Requirements:

- contrast of at least 4.5:1 on `bg`, `surface` and `mark-passage`, checked by a test;
- neighbouring numbers differ clearly, also with red-green blindness;
- Jesus' red differs from `accent`, which is a reddish brown in the light theme.

Colour is never the only information: the legend and the word detail name the speaker.

## German words

Resolved on the server (`SpeakerTextResolver`, pure), for the chosen level with its own mapping:

1. A German word takes the speaker of the original words it is mapped to. If they differ, the majority decides, then the first.
2. A word without mapping takes the speaker of the nearest mapped words before and after it in the verse if both agree. At the edge of a verse, the one neighbour decides, together with the last or first word of the adjacent verse.
3. If they do not agree, it has no speaker.

## Endpoint

`GET api/speakers/chapter/{bibleBookId}/{chapter}?level=` (public, weak ETag):

- `speakers`: `id`, `key`, `nameDe`, `nameEn`, `colorRank`, ordered by first appearance;
- `german` and `original`: ranges `verse, from, to, speakerId`, plus `alternatives` and `origin` (`source`, `filled`, `own`) where they apply.

Maintainers also get the proposed tags (`private, no-store`).

## UI

- **`ReaderViewMenu` ("Aa")**: "Sprecher" with "Aus", "Nur Jesus", "Alle Sprecher", in "Fließtext" and "Buch", stored in `uw.reader.speakers`. The data is loaded only when it is not "Aus".
- **Words**: `ReaderWord`, `BookWordButton` and the original words in "Grundtext" get `data-speaker`. The colours are CSS rules below `data-speakers` on the chapter, so switching renders no word again. The number comes from a store with a subscription per word, as for marks. Only the colour changes, never weight or spacing, so no line of the book view moves. Selection and search marks stay visible on top.
- **`SpeakerLegend`** (new component, propose it before building): the speakers of the chapter with their colours and names, below the chapter heading, or in the bar of the book view for the visible chapters. With the attribution of the source. Hidden with "Aus".
- **Word detail**: a line "Sprecher: Petrus", with "unsicher, auch: Gott" where the source names alternatives. Shown independently of the setting.
- In the book view a page can show two chapters. Each uses its own colours, so a rare speaker may change colour at the chapter number.
