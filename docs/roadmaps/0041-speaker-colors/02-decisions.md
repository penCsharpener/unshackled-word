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

The measurements of the source, before and after its repair: [02a](02a-measurements.md).

## Findings the plan rests on

- **Do not join on MACULA ids.** The dataset was built on another MACULA version: from Gen 4:22 on, for example, the numbers in a verse are shifted by one, and 8,425 ids do not exist in our files. The dataset brings its own word list with text, so `MaculaStepAligner` aligns that list directly with STEP. The 900 MB of the optional `macula` step are then not needed.
- STEP word ids are `SERIAL`. The LXX links seed already identifies STEP words by reference, position and word hash; the same is used here.
- `AgentRuns` already carries modes with their own executor, estimate, cost cap and review (`form-fill`, `lxx-tag`).
- The suggestion workflow exists for TSK (migration 0046) and printed editions (0077).
