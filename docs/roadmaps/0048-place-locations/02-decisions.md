# 0048 · Decisions

## Assumed defaults (not confirmed)

1. **Source:** `openbibleinfo/Bible-Geocoding-Data`, the upstream, pinned to a full commit hash. Reason in [03](03-source-and-licences.md).
2. **Only certain matches are written.** A match belongs to one verse. Without one the word detail looks as it does today. Rule in [04](04-matching.md).
3. **Match certainty and location certainty are different things.** The first decides whether a row is stored. The second is a statement of the dataset and is shown to the reader. A disputed location never gets a pin.
4. **No OpenStreetMap-derived data** is stored.
5. **Map:** own SVG map on public-domain Natural Earth outlines, no new dependency. Links to outside maps are plain links, to OpenStreetMap. **Confirmed by the maintainer 2027-01-02.** Comparison in [06](06-map-and-ui.md).
6. **STEP's own map links stay unused.** They are not a fallback for verses without a match.
7. **Access:** read-only and public, like the other study tools. The import runs from `/edit/setup` and the SeedDb CLI.

## Findings in the code

- `WordDetailRepository.GetNamedEntityAsync` finds the person or place for a Strong's number and returns nothing when it is ambiguous. `NamedEntityRow` carries only kind, name and brief, so a key for the place has to be added.
- `StepPlaceLexicon."Strongs"` is unique today (1,006 of 1,006), so it can serve as the join key. `"Id"` is an identity column and not a safe key across a new lexicon import.
- `StepPlaceLexiconEntryParser` drops the column "OpenBible name" of the STEP file, and it reads the references of the first name form only. The matching needs the name column and all references.
- STEP files come from `master`, not from a pinned commit. Match counts can change with a later STEP download.
- The dataset counts verses the English way, as STEP does. `IVerseCountingMap` already converts to the reader's Hebrew counting.
- `StrongsDictionaryImporter` is the pattern to copy: pinned commit, skip if that commit is already imported, replace in one transaction.
- The next migration number is 0096. `Components.md` has no map component. The frontend draws its charts itself.
