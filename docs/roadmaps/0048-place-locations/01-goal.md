# 0048 · Goal

The word detail names a place ("Ort: Abana, A river of Damascus …") since 0.32.25, but not where it is. The dev database holds 1,006 places in `StepPlaceLexicon`.

STEP does ship a Google Maps link per place, and we import it (`GoogleMapsLinks`), but never show it. It is not good enough to show:

- 32 links hold no position (`@0,14z`), others are empty (`@,14z`).
- 56 places share the Jerusalem position. 277 places are only marked "near" another place, which the stored link does not reveal.
- The link says nothing about certainty. It looks as exact for a disputed village as for Jerusalem.

The Bible geocoding data of OpenBible.info has what is missing: a point, the kind of point, and how far scholars agree.

## End state

- In every verse with a certain match the word detail shows the location of the place: a small map and the modern name when the location is well supported, otherwise "Lage umstritten" with the candidates, or "Lage unbekannt".
- The reader has a study tool "Orte" that lists the places of the open chapter and shows them on one map.
- No browser request goes to a third party unless the reader clicks a link.
- The data is downloaded by the seed step at a pinned commit, attributed, and not part of the CC0 seed.

## Out of scope

- Thumbnails and other images of the dataset (licence differs per image, 180 MB).
- Region outlines, river courses and other geometry (partly OpenStreetMap, see [03](03-source-and-licences.md)).
- Journeys, routes, historical borders, maps per period.
- German place names and German descriptions. STEP names stay English, as today.
- Own corrections to locations or manual matches by maintainers. Signal to revisit: maintainers keep asking for places from the unmatched list.
- Places in the MCP server, the printed book view and the vocabulary trainer.
