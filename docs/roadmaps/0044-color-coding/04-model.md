# 0044 · Model

```
ColorLayers 1─n ColorStyles            meaning and look (legend)
            1─n ColorSpans      ─ ColorSpanWords, ColorSpanGerman    way 1: in the reader
            1─n ColorBulkTags   ─ ColorBulkTagKeys, ColorBulkTagExceptions   way 2: by Strong's number
```

Both ways point to a style, so a changed style changes all its tags. All tables are empty after installation. In the interface a bulk tag is called a "Regel" ([07](07-editor.md#rules)).

## Styles

Every kind of mark is one nullable column with a colour, so a style is any combination ("background yellow and underline green"), each kind at most once. Colours are **names of design tokens**, never values: `yellow`, `orange`, `red`, `pink`, `purple`, `blue`, `teal`, `green`, `brown`, `grey`. Each has a pale tone for areas and a dark tone for lines ([06](06-rendering.md#colours)).

## DDL

Migration `0088_ColorLayers.sql`, idempotent, with `COMMENT ON`; schema `"unshackled-word"` left out here.

```sql
CREATE TABLE "ColorLayers" (
    "Id"              int4 GENERATED ALWAYS AS IDENTITY PRIMARY KEY
  , "SeedKey"         uuid         NOT NULL UNIQUE     -- identity across installations
  , "Name"            varchar(80)  NOT NULL
  , "Description"     varchar(500) NULL
  , "CreatorUserId"   int4         NULL REFERENCES "Users" ("Id")   -- NULL = imported, read-only
  , "Cc0ConfirmedAt"  timestamptz  NOT NULL
  , "InSeed"          bool         NOT NULL DEFAULT false           -- set by a maintainer
  , "HiddenAt"        timestamptz  NULL
  , "HiddenReason"    varchar(300) NULL
  , "CreatedAt"       timestamptz  NOT NULL DEFAULT now()
  , "UpdatedAt"       timestamptz  NOT NULL DEFAULT now()           -- every write below the layer bumps it
);
CREATE TABLE "ColorStyles" (
    "Id"         int4 GENERATED ALWAYS AS IDENTITY PRIMARY KEY
  , "LayerId"    int4        NOT NULL REFERENCES "ColorLayers" ("Id") ON DELETE CASCADE
  , "Name"       varchar(60) NOT NULL                  -- the meaning, shown in the legend
  , "SortOrder"  int2        NOT NULL
  , "Background" varchar(8) NULL, "Brackets" varchar(8) NULL
  , "Quotes"     varchar(8) NULL, "QuotesDouble" bool NOT NULL DEFAULT false
  , "Underline"  varchar(8) NULL, "DottedUnderline" varchar(8) NULL
  , "Box"        varchar(8) NULL, "Circle" varchar(8) NULL, "MarginLine" varchar(8) NULL
  , "Bold"       bool NOT NULL DEFAULT false, "Italic" bool NOT NULL DEFAULT false
    -- CHECK: at least one mark; CHECK per column: one of the ten names
);
CREATE TABLE "ColorSpans" (
    "Id" int4 GENERATED ALWAYS AS IDENTITY PRIMARY KEY
  , "LayerId" int4 NOT NULL REFERENCES "ColorLayers" ("Id") ON DELETE CASCADE
  , "StyleId" int4 NOT NULL REFERENCES "ColorStyles" ("Id")
  , "BibleBookId" int4 NOT NULL, "Chapter" int4 NOT NULL           -- as in the reader
  , "CreatedAt" timestamptz NOT NULL DEFAULT now()
);  -- index ("LayerId", "BibleBookId", "Chapter")
CREATE TABLE "ColorSpanWords" (
    "SpanId" int4 NOT NULL REFERENCES "ColorSpans" ("Id") ON DELETE CASCADE
  , "LxxRefId" int4 NOT NULL, "Position" int4 NOT NULL, "Occurrence" int2 NOT NULL
  , "WordHash" char(8) NOT NULL
  , PRIMARY KEY ("SpanId", "LxxRefId", "Position", "Occurrence")
);
CREATE TABLE "ColorSpanGerman" (                                   -- words of the unrevised Elb1871
    "SpanId" int4 NOT NULL REFERENCES "ColorSpans" ("Id") ON DELETE CASCADE
  , "HebRefId" int4 NOT NULL, "PositionInVerse" int4 NOT NULL
  , "Added" bool NOT NULL                                          -- false = left out
  , "WordHash" char(8) NOT NULL
  , PRIMARY KEY ("SpanId", "HebRefId", "PositionInVerse")
);
CREATE TABLE "ColorBulkTags" (
    "Id" int4 GENERATED ALWAYS AS IDENTITY PRIMARY KEY
  , "LayerId" int4 NOT NULL REFERENCES "ColorLayers" ("Id") ON DELETE CASCADE
  , "StyleId" int4 NOT NULL REFERENCES "ColorStyles" ("Id")
  , "WordClasses" varchar(10)[] NOT NULL DEFAULT '{}'              -- person, place, people, cardinal, ordinal
  , "SortOrder" int2 NOT NULL
);
CREATE TABLE "ColorBulkTagKeys" (
    "BulkTagId" int4 NOT NULL REFERENCES "ColorBulkTags" ("Id") ON DELETE CASCADE
  , "StrongsKey" varchar(10) NOT NULL                              -- H4397H, or H4397 for all letters
  , "Excluded" bool NOT NULL DEFAULT false                        -- true = never hit, also within a class
  , PRIMARY KEY ("BulkTagId", "StrongsKey")
);
CREATE TABLE "ColorBulkTagExceptions" (                            -- occurrences left out
    "BulkTagId" int4 NOT NULL REFERENCES "ColorBulkTags" ("Id") ON DELETE CASCADE
  , "LxxRefId" int4 NOT NULL, "Position" int4 NOT NULL, "Occurrence" int2 NOT NULL
  , "WordHash" char(8) NOT NULL
  , PRIMARY KEY ("BulkTagId", "LxxRefId", "Position", "Occurrence")
);
```

`Position` is the `PositionInVerse` of the STEP word. A row whose `WordHash` no longer matches is not applied; the layer page counts such rows. Style and layer of a span or bulk tag must agree: checked in the service, inside the transaction. Deleting a style in use needs a decision: move its rules and tags to another style, or delete them with it.

Limits: 20 layers per user, 30 styles and 100 bulk tags per layer, 200 Strong's keys per bulk tag, 5,000 spans per layer.

## Bulk tags

### Why a rule and not rows

- **Size:** persons and places are 29,400 source words. As a rule they are one row.
- **It stays right:** a corrected link or a new STEP import applies by itself. Rows would have to be rebuilt for all layers.
- **It costs nothing:** the chapter answer loads the source words of the chapter anyway, with Strong's number and grammar code. Matching is a lookup in memory.
- Rows would make single occurrences editable. The exceptions do that with one row each.

### Which German words

A Hebrew word often stands for several German ones ([03](03-span-investigation.md#measured)). A rule has no selection to go by, so it takes only the **content words**: of the German words linked to a source word, those tagged in `Elb1871Morphology` as article, conjunction, preposition, pronoun or particle (`ART`, `KO*`, `APPR*`, `APZR`, `PPOS*`, `PPER`, `PRF`, `PREL*`, `PTK*`) are left out. If nothing remains, all are kept. No added words, no filling.

Effect: "und der **Engel**" instead of the whole phrase. The Hebrew angel keys cover 218 German words, 114 after this rule. Hebrew names: 42,387 and 33,797.

### Word classes and data

What a rule can name, and whether the data can find it. The classes have no colour and no default rule.

| Wanted | Source | Measured |
|---|---|---|
| One word, for example "Engel" | Strong's keys `G0032G`, `H4397H`, `H4398`. STEP separates messengers: `G0032H`, `H4397G` | 279 of the 288 German words beginning with "Engel" or "Erzengel" |
| Proper names | Grammar code: Hebrew `Np` + `m`/`f` (person), `l` (place); Greek `N-…-P`, `-L`; peoples: Hebrew `Ng`, Greek `-PG`, `-LG` | persons 15,744 + 3,016, places 10,719 + 960 source words (Hebrew + Greek) |
| Numerals | **Not from the grammar code** (below), but from a list of Strong's numbers | 3,348 of the 3,660 German cardinals, 910 of the 1,011 ordinals |

- **Names** (`person`, `place`, `people`): STEP codes "Gott", "Herr", "Christus" and YHWH as titles (Hebrew `Npt`, Greek `-T`), and there is **no class for titles**. Two are coded as persons all the same: `H3050` "Jah" (48 times) and `G2424G` "Jesus" (987 times). The class `person` leaves them out by a fixed list in code, with a test. Other people of that name (`G2424H` to `K`, Joshua among them) stay in. All of these words can still be tagged by their Strong's number. The German tag `NE` is no substitute: it also marks "Königs", "Ellen" and "Laß".
- **Cardinals** (`cardinal`): the Hebrew code `Ac` also stands for "nach", "zwischen", "noch" and "sehr", and misses many real numerals coded as nouns (`HNcbsa`, "drei"). So the class is a list of Strong's numbers in code: 39 Hebrew and Aramaic, 37 Greek including `G1520`. It also hits "ein" and "beide" where the source has the numeral; whoever does not want that excludes `G1520` and `H0259`.
- **Ordinals** (`ordinal`), also a list: Hebrew and Aramaic `H7223G`, `H8145`, `H7992`, `H7243`, `H2549`, `H8345`, `H7637`, `H8066`, `H8671`, `H6224`, `H7244`, `H8523B`, `H8578`; Greek `G4413G`, `G1208`, `G5154`, `G5067`, `G3991`, `G1623`, `G1442`, `G3590`, `G1766`, `G1182`, `G1734`, `G1428`, `G5065`, `G4003` (1,013 source words). Hebrew uses cardinals from eleven on, which the first list has. Left out: `H7223H`/`I` and `G4413H` to `J` ("forefathers", "chief", "best"). It also hits "zuerst", "Drittel" and "der andere" where the source has the ordinal.

### Key match

The root key of the STEP word counts (`H9009/{H4397H}` → `H4397H`), without the instance suffix (`_A`). A key without a letter matches all letters.

## Precedence

Per word and **per kind of mark**, not per tag:

1. **Reader tags win over bulk tags.** A word with an underline from a rule, inside a passage with a background, has both. If the passage has its own underline, that one is drawn.
2. Among bulk tags, one that names the Strong's key wins over a word class, then `SortOrder`. An excluded key or an exception ends this rule for the word; other rules still apply.
3. Several reader tags on one word are all drawn ([06](06-rendering.md#several-tags-on-one-word)).

**One occurrence without the bulk tag:** an exception row. **One occurrence with another look:** a reader tag on it, which wins for its kinds of mark; add the exception if nothing of the rule should remain.
