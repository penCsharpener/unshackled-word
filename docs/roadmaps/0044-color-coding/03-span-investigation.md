# 0044 · Can a tag be a span?

Question of the maintainer: can tags be stored as spans, so that untagged words in between take the colour of those around them?

**Answer: yes for the look, no for the storage.** Between words of one tag, words *without a link* are filled. Words linked to something else are not. A stored source interval "from word 3 to word 9" would colour words nobody selected.

## Measured

Dev database, 2026-12-28, read-only, unrevised Elb1871 with its current mapping.

### Links of German words

| | OT | NT |
|---|---|---|
| German words | 552,868 | 169,885 |
| linked to a source word | 98.3 % | 81.0 % |
| added word with a linked parent (`ParentGermanWordId`) | 1.5 % | 18.9 % |
| neither | 1,391 (0.25 %) | 134 (0.08 %) |

Commas and full stops are part of the word ("Erde."), so they need no rule. Unlinked German words are therefore **not** the problem; the parent link solves nearly all.

### Test selections

Every piece between two punctuation marks with at least two words was treated as a selection: 90,351 in the OT, 28,488 in the NT.

| | OT | NT |
|---|---|---|
| source words of the selection are contiguous | 85 % | 69 % |
| … after filling source words that no German word is linked to (mostly Greek articles) | 93 % | 95 % |
| stored as **interval**: selections that also colour other German words of the verse | 19.9 % | 6.2 % |
| stored as **word set**: the same | 18.3 % | 2.6 % |
| word set, with parent rule: German selection reproduced exactly | 81 % | 91 % |
| exact with filling of unlinked German words on top | 81 % | 91 % |
| selection without any linked word | 37 | 30 |

Three conclusions:

1. **Filling matters on the source side, hardly on the German side.** It joins the pieces of 26 % of the NT selections in Greek, but makes only 49 of 118,839 German selections exact.
2. **An interval is worse than a set**, above all in the NT, where word order differs.
3. **The real difficulty is Hebrew words that stand for several German ones.** וְהָאָרֶץ is "Und die Erde". Whoever tags only "Erde" gets "Und die Erde". Of the German nouns, 64.8 % in the OT share their Hebrew word with other German words (NT 3.3 %). No span model solves this; only knowing which German words were meant does.

### Check with the real code (0044.4b)

`SeedDb -- color-spans-check`, dev database, 2026-12-28, level 0: every selection saved with `ColorChapterService` and `ColorSpanRepository`, read back, and rolled back per chapter. A piece ends at `.,;:!?`, also before closing quotes and brackets; the counts differ slightly from the measurement above.

| | OT | NT |
|---|---|---|
| selections | 90,340 | 28,551 |
| without a source word, also through a parent (refused) | 33 | 4 |
| saved and back exactly in Elb1871 | 90,307 (all) | 28,547 (all) |
| stored corrections: none / 1–3 / more | 73,301 / 15,312 / 1,694 | 26,008 / 2,414 / 125 |
| runs in the original: one / two / three or more | 83,297 / 6,695 / 315 | 26,844 / 1,600 / 103 |
| split in the original | 7.8 % | 6.0 % |

No revised verse exists in the dev database, so none was checked.

## Recommended model

A reader tag (`ColorSpans`) stores:

- **the set of source words** the selection is linked to (`ColorSpanWords`), an added word counting through its parent;
- **corrections** (`ColorSpanGerman`): the words of the unrevised Elb1871 where the projection differs from the selection, each as "add" or "leave out". 81 % and 91 % of the test selections need none; most others need one to three.

Projection to German, at read time, in this order:

1. words linked to a source word of the set;
2. added words whose parent is coloured;
3. words with neither link nor parent, if the nearest other words before **and** after them are coloured by the same tag;
4. the corrections, which always win.

Projection to Greek and Hebrew: the set, then rule 3 for source words that no German word is linked to.

So the selection looks **exactly** as made in Elb1871, and as close as the links allow everywhere else. The fill is never stored: if a link is corrected later, the picture follows.

### Span ends

| Case | Behaviour |
|---|---|
| Leading article or "und" that belongs to the first Hebrew word ("**die** Erde") | Coloured only if selected. Otherwise "leave out". In Hebrew the whole word is coloured: prefixes are not separate words. |
| Leading or trailing added word whose parent is in the tag | The same: the selection decides, by a correction. |
| Only added words selected ("einen" without "Sohn") | The source word of the parent is stored, the parent word is "left out". |
| Word at the edge with neither link nor parent | Never filled, because it has a coloured neighbour on one side only. If selected: "add". |
| Punctuation at the end ("Erde." or a trailing bracket) | Belongs to the word, but is not drawn over at the end of a run. Inside a run it is. |
| Nothing selected has a source word (67 test selections) | Refused: "Diese Wörter haben kein Gegenstück im Grundtext." |

### Discontiguous results

- A tag can fall into several **runs** in another text. Each run is drawn complete, with its own brackets or box. One pair of brackets around everything would include words that are not tagged.
- In Greek, 5 % of the NT test selections stay split, 7 % in Hebrew.
- A linked word between two runs, such as "aber", is **not** coloured. This is the difference from the span idea, on purpose: that word was visibly left out or stands elsewhere in the German text.

### Verse borders

- One tag may cross verses. Rule 3 works over the border within the chapter, so the asterisk between verses in the book is filled too.
- 519 German words in the OT and 169 in the NT are linked to another verse. As in 0041, such a link counts only for a word without a link into its own verse.

### Other levels

A revised verse has its own mapping. Corrections reach it through `RevisionWords.BasePositionInVerse`; a new word without a base position follows its links only. **Not measured**, because the dev database has no revised verses.
