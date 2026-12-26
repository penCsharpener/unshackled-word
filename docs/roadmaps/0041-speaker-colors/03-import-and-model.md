# 0041 · Import and model

## Download (pinned commits)

| Repository | Commit | Files |
|---|---|---|
| `Clear-Bible/speaker-quotations` | `b09e308a3a1aafdb7d6c75baf0fe2a31d61601da` | `tsv/Clear-Aligned-Projections.tsv` (1 MB), `tsv/alignment-quotations-clear.tsv` (33 MB) |
| `sillsdev/Glyssen` | `504e1435280db14474e63fb43cae862fe94b1ccb` | `GlyssenCharacters/Resources/CharacterVerse.txt` (1 MB) |

To `temp/SeedData/Speakers/` with `commit.txt`, settings under `AppSettings:DatabaseSeeding:Speakers`, like MACULA (0033).

## Steps of the import (`UnshackledWord.Seeding/Speakers`)

Each step is a pure class with tests; only the importer touches the database.

1. **Read** the word list (`depth`, id, reference, text) and the spans. Span ends are looked up in this list, not in our MACULA tables.
2. **Align** the word list with the STEP words verse by verse (`MaculaStepAligner`; Hebrew by `AltChapter`/`AltVerse`, morphemes joined per word).
3. **Assign** the speaker of each span to its STEP words. `ALT SPEAKER` becomes the list of alternatives. A STEP word without counterpart takes the speaker of its neighbours if both have the same one.
4. **Fill** quoted words (depth 2 or more) without a speaker when Glyssen names exactly one speaker for the verse. Lines with the quote types `Potential`, `Rare`, `Indirect`, `Hypothetical` and `Quotation` and the characters `narrator-*` and `Needs Review` do not count. Such words get `Origin = 'verse'`.
5. **Report** to `temp/speakers/report.tsv` per book: words, aligned, with speaker, filled, still open.

Details fixed in 0041.3:

- A span boundary without a clear id (`n`, `nNOCLEARID`) is derived from the other boundary: the border of the quotation (depth 2 or more), within the verses of the speech.
- Spans of `narrator-*` name no speaker and are no error; their words follow the depth rule.
- The Hebrew section marks that STEP appends to a word are removed before the comparison.
- A speaker cell may hold several names joined with "/": the first is the speaker, the others are alternatives. An unknown name is listed in the report.
- A verse in which Glyssen has an unknown name is not filled.
- An unchanged result writes nothing.

### Repair of the source

Why: [02](02-decisions.md#two-systematic-errors-of-the-source-found-in-00414-2026-12-25). Done in 0041.3b, between assigning (3) and filling (4), by the pure `SpeakerDialogueRule`. It works on whole speeches (the STEP words of one span) and their verses in the English counting of Glyssen.

- **The character counts, not the casting hint:** where a span names the "Default Character" of a Glyssen line, and no line of the verse names it directly, the "Character ID" of that line replaces it. The angel of Yahweh is the angel of Yahweh. Jesus is taken out of every Old Testament row (Glyssen's Character ID is "Jesus" in Isaiah 63).
- **Candidates** of a verse are the speakers of its Glyssen lines, without `Alternate`, the ignored quote types, `narrator-*` and `Needs Review`. A speech is a **dialogue speech** when one of its verses has two or more.
- **Only one candidate common to all verses** of a dialogue speech: it speaks. A long speech is not opened because one of its verses has a second speaker.
- **Else the referent** of the speech verb (`SPEAKER REFERENT LABEL (CLEAR)`) decides when it names exactly one candidate. Label and source names are compared by their first words without brackets, appositions, articles, possessives and plural endings ("Jews (the Jewish people)" = "Jews, the"; "Yahweh" = God). "man", "king", "priest" and the like do not match a longer name.
- **A referent naming several candidates** ("Jewish chief priests,Jewish elders"), among them the one of the span, is a joint speech: that one with the others as alternatives.
- **Consistency:** when all speeches of a dialogue verse would get the same speaker, those taken from the referent are opened (1 Samuel 17:37). Beside a speech of the verse that stays open, a referent is only taken when the span names the same speaker.
- **Elimination:** a speech without referent keeps the speaker of its span when the only other speech of the verse was decided by the referent for the other of two candidates (Matthew 22:21).
- **Doubtful verses:** with one certain candidate only, a speech is opened when Glyssen notes `Needs Review` for the verse and the referent names none of the speakers of the span (Genesis 18:5 and 18:9).
- **Opened** words have `Origin` `open`, no speaker and the candidates as alternatives. Step 4 does not fill them. They go to the AI run.

Further signals were not added: subject of the speech verb is the referent itself, and the speakers of the neighbouring verses would be a guess.

**Rebuild on existing installations:** the step `speaker-source` is re-runnable and compares the computed rows with the stored ones, not only the commits, so running it once after the update writes the repaired rows. It also runs after every STEP import, like the MACULA alignment.

**Hand-checked speeches** (`tests/UnshackledWord.Tooling.SeedDb.Tests/Speakers/Fixtures/dialogue-speeches.csv`): 240 speeches, our own judgement (verse, word positions, speaker keys). `SpeakerDialogueFixtureTests` runs the rules over the cached download and fails on a wrong speaker; it is skipped where `temp/SeedData/Speakers` is missing.

## Tables (`0081_Speakers.sql`, the cache in `0082_SpeakerSource.sql`)

```sql
CREATE TABLE IF NOT EXISTS "unshackled-word"."Speakers"
(
    "Id"        int4         GENERATED ALWAYS AS IDENTITY,
    "Key"       varchar(80)  NOT NULL,           -- 'jesus', 'peter', 'pharisees'
    "NameDe"    varchar(120) NOT NULL,
    "NameEn"    varchar(120) NOT NULL,
    "ColorRank" int4         NULL,               -- 0 = most words after Jesus; NULL = Jesus
    CONSTRAINT "Speakers_PK" PRIMARY KEY ("Id"),
    CONSTRAINT "Speakers_Key_UQ" UNIQUE ("Key"),
    CONSTRAINT "Speakers_ColorRank_UQ" UNIQUE ("ColorRank") DEFERRABLE INITIALLY DEFERRED -- an import may move ranks
);

-- names of the downloaded data; several names can mean one speaker
CREATE TABLE IF NOT EXISTS "unshackled-word"."SpeakerSourceNames"
(
    "SourceName" varchar(150) NOT NULL,
    "SpeakerId"  int4         NOT NULL,
    CONSTRAINT "SpeakerSourceNames_PK" PRIMARY KEY ("SourceName"),
    CONSTRAINT "SpeakerSourceNames_Speakers_FK" FOREIGN KEY ("SpeakerId") REFERENCES "unshackled-word"."Speakers" ("Id")
);

-- rebuildable cache of the download, CC BY 4.0 / MIT, never in the seed
CREATE TABLE IF NOT EXISTS "unshackled-word"."SpeakerSourceWords"
(
    "LxxRefId"      int4       NOT NULL,
    "Position"      int4       NOT NULL,
    "Occurrence"    int2       NOT NULL,         -- 0, except where STEP has two words at one position
    "SpeakerId"     int4       NULL,             -- NULL = quoted, but the speaker is open
    "AltSpeakerIds" int4[]     NULL,
    "Origin"        varchar(5) NOT NULL,         -- span | verse | open
    CONSTRAINT "SpeakerSourceWords_PK" PRIMARY KEY ("LxxRefId", "Position", "Occurrence"),
    CONSTRAINT "SpeakerSourceWords_Speakers_FK" FOREIGN KEY ("SpeakerId") REFERENCES "unshackled-word"."Speakers" ("Id"),
    CONSTRAINT "SpeakerSourceWords_Origin_CK" CHECK ("Origin" IN ('span', 'verse', 'open'))
);

-- our own layer, CC0, in the seed
CREATE TABLE IF NOT EXISTS "unshackled-word"."SpeakerWordTags"
(
    "LxxRefId"        int4        NOT NULL,
    "Position"        int4        NOT NULL,
    "Occurrence"      int2        NOT NULL,      -- as in SpeakerSourceWords
    "Status"          varchar(9)  NOT NULL,      -- proposed | confirmed
    "SpeakerId"       int4        NULL,          -- NULL = the narrator
    "WordHash"        char(8)     NOT NULL,      -- as in assets/seed/lxx/links.csv
    "Source"          varchar(5)  NOT NULL,      -- human | ai
    "AgentRunId"      int4        NULL,
    "UpdatedByUserId" int4        NULL,
    "UpdatedAt"       timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT "SpeakerWordTags_PK" PRIMARY KEY ("LxxRefId", "Position", "Occurrence", "Status"),
    CONSTRAINT "SpeakerWordTags_Speakers_FK" FOREIGN KEY ("SpeakerId") REFERENCES "unshackled-word"."Speakers" ("Id"),
    CONSTRAINT "SpeakerWordTags_Status_CK" CHECK ("Status" IN ('proposed', 'confirmed')),
    CONSTRAINT "SpeakerWordTags_Source_CK" CHECK ("Source" IN ('human', 'ai'))
);
```

Also `SpeakerImports` (commit per source, like `MaculaImports`), `SpeakerTagAudit` (append-only, one row per write with the words before and after; migration 0083) and, from 0041.7 (migration 0084), `SpeakerTagProposals` (suggestions of users, the pattern of `TskCurationProposals`) and `SpeakerImportBooks` (the report counts per book, rewritten by every run of `speaker-source`).

0083 also adds `Speakers.CreatedByUserId`: set for speakers created in the app. The step `speakers` never changes them; a speaker of the files that wants a rank one of them holds gets the next free rank. Their keys are not in `speakers.csv`, so the seed of 0041.9 must export them too.

`LxxRefId` and `Position` do not identify every STEP word: 75 Hebrew positions hold two words (two Hebrew verses in one English verse, and Deuteronomy 30:16). `Occurrence` counts them in id order and is part of the key of both tables.

**What a word shows:** its confirmed tag, else the source. Proposed tags are visible to maintainers only. A tag whose `WordHash` no longer matches the STEP word is not applied and is listed in the review.

## Seed (`assets/seed/speakers/`)

| File | Content | Licence |
|---|---|---|
| `speakers.csv` | `Key,NameDe,NameEn,ColorRank` | German names and ranks CC0; keys and English names follow Glyssen (MIT) |
| `source-names.csv` | `SourceName,Key`, with the MIT notice beside it | MIT (Glyssen) |
| `tags.csv` | our layer as ranges within a verse: `LxxRefId,From,To,WordsHash,Speaker,Status,Source` | CC0 |

- Names and ranks are written once from the measured list and then edited by hand. **`ColorRank` is fixed data**, not recomputed after a correction, so that colours never jump. New speakers are appended.
- `tags.csv` follows the rule of 0034: confirmed rows and AI proposals, a proposal never replaces a confirmed row, no user ids, no dates. Suggestions of users are not exported.
- Nothing of `SpeakerSourceWords` is exported, not even rows filled from Glyssen.

Catalog steps: `speakers` (assets), `speaker-source` (download, 35 MB, requires `step-text` and `speakers`) and `speaker-tags-seed` (assets). All run by default.
