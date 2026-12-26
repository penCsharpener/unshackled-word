# 0041 · Decisions

## Decided by the maintainer (2026-12-25)

| Topic | Decision |
|---|---|
| Data | MACULA Quotation and Speaker Data as downloaded base, plus our own CC0 layer for corrections and AI gap filling |
| Scope | Whole Bible in the first version |
| Colours | Per chapter. Jesus is always red. The others are ranked by the number of words they speak, so that frequent speakers keep their colour; a colour is free for rarer speakers where its owner does not appear |
| Editing | Users suggest, maintainers merge |
| Original text (2026-12-26) | The original text has the speaker colours of the German everywhere: also "Satzbau", "LXX" and the eye view below a verse. Septuagint words without a link to the Hebrew stay uncoloured, as do words whose linked Hebrew words have different speakers (0041.5g) |
| Design (2026-12-26) | The nine colours, the place of the legend and the components `SpeakerLegend`, `SpeakerName`, `SpeakerEditor`, `SpeakerVerse` and `SpeakerPicker` are approved as in [04](04-reader.md) and [05](05-editing-and-ai.md) |

## Assumptions (change them here if they are wrong)

- **The colours are off by default.** The menu "Aa" offers "Aus", "Nur Jesus" and "Alle Sprecher", remembered per browser. Otherwise the text would change for everyone at the update.
- **The outermost speaker counts.** Where the narrator himself quotes ("… damit erfüllt würde"), the source names the quoted person or `scripture`; that is kept.
- **Variants of one speaker are one speaker:** "Pharisees, some" and "Pharisees, other" are Pharisees, "Joshua (old)" is Joshua, "Jesus (child)" is Jesus.
- **A disputed passage shows the first speaker of the source** and is marked uncertain. In John 3:10–21 the source gives everything to Jesus and names no alternative; that is an interpretation too.

## Sources

| Source | Licence | Use |
|---|---|---|
| [Clear-Bible/speaker-quotations](https://github.com/Clear-Bible/speaker-quotations) | CC BY 4.0, © 2023 Clear Bible, Inc | Speaker spans and quotation depth per word (files `Clear`, the consensus of several translations) |
| [sillsdev/Glyssen](https://github.com/sillsdev/Glyssen) `CharacterVerse.txt` | MIT, © SIL and Faith Comes By Hearing | Speakers per verse, to fill gaps |

- Both are downloaded on the fly, shown as attribution on the About page and at the legend, and **never exported into our seed**.
- Other finds: STEP and MACULA Greek/Hebrew carry no speakers. Logos has a "Reported Speech" dataset, but no open licence was found for it.
- The source names of the speakers are needed as keys in one repo file (`source-names.csv`). They come from Glyssen, so this file ships with the MIT notice and is not declared CC0. The same holds for the keys and English names in `speakers.csv` (found in 0041.2; the maintainer decides whether to reword them).

## Measured (2026-12-25)

| | OT | NT |
|---|---|---|
| Speakers after merging obvious variants | 643 | 295 |
| Chapters with speech | 751 | 209 |

- 7,306 spans cover 274,198 of 612,182 words and morphemes. Only 25 spans have unusable boundaries.
- 23,991 covered words also name an alternative speaker, nearly all in the prophets (God or the prophet).
- 5,371 words stand in a quotation but have no speaker. Glyssen names exactly one speaker for 2,443 of them (158 verses, e.g. John 4:36, 7:22 and 14:9–21). **About 250 verses with 2,928 words remain for the AI.**
- Most words: God 97,000, Jesus 31,000, Moses 26,000, David 6,900, Job 5,900. In the NT: Jesus, Paul 2,764, Peter 2,230.
- Half of the chapters have at most 2 speakers, 90 % at most 5, the maximum is 13.
- With 8 colours besides red, speakers of more than one chapter keep their colour in **93 %** of their chapters, and only 286 words in the whole Bible find no free colour. God and Peter never change theirs.

## Measured against the database (0041.3, 2026-12-25)

These figures replace the estimates above where they differ. Unit: STEP words (Hebrew words, not morphemes).

| | OT | NT |
|---|---|---|
| Source words aligned with STEP | 303,701 of 304,652 (99.69 %) | 137,946 of 138,012 (99.95 %) |
| `Origin` span | 142,793 | 53,521 |
| `Origin` verse (filled from Glyssen) | 1,114 | 398 |
| `Origin` open | 1,946 | 370 |

- No book is below 98 %. Without removing the Hebrew section marks (ס, פ) that STEP appends to words, Lamentations reached only 94 %.
- 2,316 words stay open (about 270 verses), for the AI. Superseded by the repair: [current counts](05c-ai-calibration.md#measured-counts).
- The 25 spans with an unusable boundary are used: the other boundary and the quotation depth give the missing one. John 14:9–21 therefore comes from the spans, not from Glyssen.
- The word list also has spans of `narrator-*` (the narrator quotes, but sometimes a speech of Jesus such as John 13:12–20). They name no speaker; Glyssen fills them where it names one.
- 15,161 words carry an alternative speaker (16,383 after the repair).

## Two systematic errors of the source (found in 0041.4, 2026-12-25)

- **Speakers of a dialogue are swapped.** Glyssen lists the speakers of a verse, often alphabetically and not in the order of the speeches. The dataset gives the speeches of the verse to these names in turn, or all to the first. In John 8:39 "Abraham ist unser Vater" is therefore given to Jesus, in Genesis 3:13 Eve and God are swapped. This affects verses with two or more certain speakers: 728 verses with 1,093 of 7,306 spans, 187 of the verses in the NT.
- **"Jesus" in the Old Testament.** Where the text has the angel of Yahweh or the figure in Ezekiel 8, Glyssen's column "Default Character" names Jesus, as a casting hint for audio recordings. The dataset takes it as the speaker (30 verses).

Rules for both: [03](03-import-and-model.md#repair-of-the-source). Principle: **no colour is better than a wrong colour.**

## After the repair (0041.3b, 2026-12-26)

Rules: [03](03-import-and-model.md#repair-of-the-source). Measured against a database; "before" is 0041.3.

| | OT before | OT after | NT before | NT after |
|---|---|---|---|---|
| STEP words with a speaker | 143,907 | 138,743 | 53,919 | 52,733 |
| Open words | 1,946 | 7,108 | 370 | 1,536 |
| Verses with open words | 212 | 606 | 55 | 162 |

| Speeches (spans) | OT | NT |
|---|---|---|
| Speaker of the span kept | 4,909 | 1,453 |
| Corrected | 150 | 195 |
| Opened | 442 | 121 |

- No Old Testament row names Jesus. Matthew 22:15–46 equals the speakers of the click dummy in all 527 words.
- **Hand-checked speeches** (speeches in dialogue verses drawn at random with fixed seeds, half OT and half NT, judged without looking at the source's speaker):

| Sample | Speeches | Right | Wrong | Open |
|---|---|---|---|---|
| Development half | 72 | 41 | 0 | 31 |
| Untouched half, first measurement | 72 | 40 | 1 (1.4 %, 2 Kings 3:8) | 31 |
| Same half, after the rules were made stricter | 72 | 33 | 0 | 39 |
| Second sample, drawn after that change | 72 | 37 | 0 | 35 |

- The first untouched half missed the goal of at most 1 % wrong, so the rule was made stricter ("beside an unresolved speech the referent needs the agreement of the span"). That half is no longer independent; the second sample is the measurement. Two smaller rules (doubtful verses, elimination) came after it was drawn, from reading chapters and Matthew 22; on it they changed one speech from open to right.
- The judgement is the AI's that built the step; no person has checked the list yet. About half of the dialogue speeches stay open. That is the price of "no colour is better than a wrong colour"; the AI run (0041.8) is to close them.

## Findings the plan rests on

- **Do not join on MACULA ids.** The dataset was built on another MACULA version: from Gen 4:22 on, for example, the numbers in a verse are shifted by one, and 8,425 ids do not exist in our files. The dataset brings its own word list with text, so `MaculaStepAligner` aligns that list directly with STEP. The 900 MB of the optional `macula` step are then not needed.
- STEP word ids are `SERIAL`. The LXX links seed already identifies STEP words by reference, position and word hash; the same is used here.
- `AgentRuns` already carries modes with their own executor, estimate, cost cap and review (`form-fill`, `lxx-tag`).
- The suggestion workflow exists for TSK (migration 0046) and printed editions (0077).
