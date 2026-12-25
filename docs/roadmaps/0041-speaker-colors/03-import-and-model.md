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

Why: [02](02-decisions.md#two-systematic-errors-of-the-source-found-in-00414-2026-12-25). Two more rules between assigning (3) and filling (4), in 0041.3b:

- **Dialogue verses** (two or more speakers in Glyssen, `Alternate` and the ignored quote types not counted): the speaker column of the span is not used. The speaker is taken from the referent of the speech verb (`SPEAKER REFERENT (CLEAR)` and its label) when it leads to exactly one of the candidates of the verse and the result is consistent within the verse. Otherwise the words are `open`, with the candidates as alternatives, and go to the AI run.
- **The character counts, not the casting hint:** where a span has the "Default Character" of Glyssen, the "Character ID" of the same line replaces it. The angel of Yahweh is the angel of Yahweh.

A re-import truncates and reloads the cache. It also runs after every STEP import, like the MACULA alignment.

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
    "Status"          varchar(9)  NOT NULL,      -- proposed | confirmed
    "SpeakerId"       int4        NULL,          -- NULL = the narrator
    "WordHash"        char(8)     NOT NULL,      -- as in assets/seed/lxx/links.csv
    "Source"          varchar(5)  NOT NULL,      -- human | ai
    "AgentRunId"      int4        NULL,
    "UpdatedByUserId" int4        NULL,
    "UpdatedAt"       timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT "SpeakerWordTags_PK" PRIMARY KEY ("LxxRefId", "Position", "Status"),
    CONSTRAINT "SpeakerWordTags_Speakers_FK" FOREIGN KEY ("SpeakerId") REFERENCES "unshackled-word"."Speakers" ("Id"),
    CONSTRAINT "SpeakerWordTags_Status_CK" CHECK ("Status" IN ('proposed', 'confirmed')),
    CONSTRAINT "SpeakerWordTags_Source_CK" CHECK ("Source" IN ('human', 'ai'))
);
```

Also `SpeakerImports` (commit per source, like `MaculaImports`), and with the editor `SpeakerTagAudit` (append-only) and `SpeakerTagProposals` (suggestions of users, the pattern of `TskCurationProposals`).

`LxxRefId` and `Position` do not identify every STEP word: 75 Hebrew positions hold two words (two Hebrew verses in one English verse, and Deuteronomy 30:16). `Occurrence` counts them in id order. **`SpeakerWordTags` (0041.6) has the same problem** and must include the occurrence or the word hash in its key.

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
