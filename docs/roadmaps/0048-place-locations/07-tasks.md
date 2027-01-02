# 0048 · Tasks

A row with `f` is the frontend of the backend row with the same number; the backend row counts as done only with it. Row 0048.1 bumps to 0.33.0, later rows raise the build number. One commit per row.

| # | Task | Depends on | Done when |
|---|---|---|---|
| | **Slice 1: data in the database** | | |
| 0048.1 | Migration 0096 and import step `place-locations` ([05](05-data-model-and-api.md)), matcher ([04](04-matching.md)), settings with the pinned commit, `SeedCatalog` entry, expected migration. Extend the STEP place parser by the OpenBible name and all references. Tests: Abana matches; Kanah gets Cana in Johannes 2 and nothing in Josua 19,28; Babylon gets one place per verse; an `osm` point is dropped; a second run changes nothing | — | The step fills the dev database with about 6,860 matches and 1,014 places, about 614 of them secure, and the report lists the skipped places by reason |
| 0048.1f | Step texts on `/edit/setup` in German and English; source entry with licence and change note on the about page | 0048.1 | An admin starts the step on `/edit/setup` and sees the counts; the about page names OpenBible.info and CC BY 4.0 |
| 0048.2 | **Open, waits for the check ([10](10-hand-check.md)).** Hand check: list of 60 matches for the maintainer (20 from STEP places with several dataset places, 20 where the names differ by number or "Mount", 20 random) with STEP name, dataset name, verse and position | 0048.1 | The maintainer has ticked all 60; for every wrong one the rule in 04 is tightened and the step runs again |
| | **Slice 2: location in the word detail** | | |
| 0048.3 | `location` in the word detail response; `NamedEntityRow` gets the lexicon's Strong's number for the join | 0048.1 | The API returns a secure location for Ninive in Jona 1,2, candidates for a disputed place, and no `location` for a person or a verse without a match |
| 0048.3f | `PlaceLocation` in the word detail with texts and links, no map yet | 0048.3, components approved | A reader opens "Ninive" in Jona 1,2, reads the modern name and opens the source in a new tab; the page itself sends no request to another host |
| | **Slice 3: map** | | |
| 0048.4 | Script and committed basemap asset from Natural Earth with a note on origin | map option B approved | The file is under 80 kB gzipped and shows coast, Dead Sea, Sea of Galilee, Jordan, Nile, Euphrates and Tigris |
| 0048.4f | `PlaceMap` and "Karte anzeigen" in the word detail. Asset loaded on first use | 0048.3f, 0048.4 | Jerusalem, Babylon and Ninive show a pin in the right spot, a river shows its name without a pin, in light and dark mode and on a 375 px phone |
| | **Slice 4: places of a chapter** | | |
| 0048.5 | Chapter endpoint with verses mapped to reader counting | 0048.3 | The places of Josua 15 come with their verses; a chapter whose counting differs from the English one returns the reader's verse numbers |
| 0048.5f | Study tool "Orte" with `ChapterPlaces`; render-count test for the list | 0048.4f, 0048.5 | In Apostelgeschichte 13 a reader sees the stations on the map, chooses one in the list and jumps to its verse; choosing re-renders only the two affected entries |
| | **Finish** | | |
| 0048.6 | **Done.** Review; `architecture.md`, `decisions-features.md`, `Components.md`, roadmap status | all | Findings are fixed or listed in the index; the network log of word detail and study tool shows only requests to our own host |
