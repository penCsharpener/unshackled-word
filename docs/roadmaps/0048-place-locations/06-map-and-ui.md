# 0048 · Map and UI

## Options

| Option | Licence | Privacy | Cost | Result |
|---|---|---|---|---|
| A. Link out only | none needed | request only on click | none | always there, but no map in the app |
| **B. Own SVG map** on Natural Earth outlines | public domain, credit not required | no outside request | no dependency, one asset of about 53 kB gzipped, own drawing code | **default** |
| C. MapLibre GL with self-hosted vector tiles | library BSD-3, tiles ODbL with visible credit | no outside request | two dependencies, a large tile file per installation, deployment change | if streets or terrain are wanted |
| D. Leaflet or MapLibre with a public tile server | library open, tiles ODbL | every view sends IP address and map area to a third party, needs consent | one or two dependencies, consent dialog, privacy text | rejected |

C and D need a dependency and therefore the maintainer's yes. Their rows come from general knowledge and were not tested. B was measured with Natural Earth 1:10m (v5.1.2): coasts, lakes and rivers between 7 and 55° E and 22 and 46° N give about 13,800 points, 165 kB, 53 kB gzipped.

**Limit of B:** Natural Earth is coarse. Israel and Jordan have only about 440 points: coast, Dead Sea, Sea of Galilee, Jordan. That is enough to see where a place lies, not to find it on the ground. Option A covers that need.

B and A together are the plan. The map takes places and a section as input and knows nothing about the outlines' origin, so C could replace it later.

## Basemap asset

A small script clips and simplifies Natural Earth once. Its output is committed as a static file with a note on origin and version, and loaded only when a map opens. Modern borders and modern city names are left out, and so are reservoirs and canals.

Result: `src/UnshackledWord.Web/src/assets/maps/basemap.json` (64 kB, 29 kB gzipped; finer inside the section "Israel"), made by `src/UnshackledWord.Web/scripts/build-basemap.py`, which names the source files with their hashes. Origin and licence also stand in the file itself.

## Word detail

Below the existing line "Ort: …":

| Certainty | German | English |
|---|---|---|
| `secure` | "Heute: Barada" and button "Karte anzeigen" | "Today: Barada", "Show map" |
| `secure`, search area | "Im Umkreis von 50 km um Nippur", because the modern name is only its middle | "Within 50 km of Nippur" |
| `secure`, somewhere in a settlement | "In Jerusalem" (Water Gate) | "In Jerusalem" |
| `secure` without a modern name: the point stands for a region (Judea, Egypt) or lies only beside the place | "Ungefähre Lage bekannt" | "Approximate location known" |
| `disputed` | "Lage umstritten. Vorschläge: …" (up to three names) | "Location disputed. Suggestions: …" |
| `unknown` | "Lage unbekannt" | "Location unknown" |

- A region or river gets its name on the map without a pin. A search area gets a circle with its radius. Only `point` and `settlement` get a pin.
- Links: "Auf OpenStreetMap öffnen" for a secure place, "Quelle: OpenBible.info (CC BY 4.0)" always. New tab, `noreferrer`.
- "Keine sichere Zuordnung" is never shown to readers; a verse without a match looks as today.

## Study tool "Orte" ("Places")

A tool next to the existing study tools, in the side panel on wide screens and in the sheet on phones. Map on top, list below: name, modern name or certainty, verse numbers. Choosing a list entry marks the pin and the other way round; choosing a verse number goes to the verse. Two buttons switch the section: "Israel" and "Mittelmeer und Orient". A note says that the list covers only places with a certain match. Empty state: "Für dieses Kapitel sind keine Orte hinterlegt."

Names on the map are shown only where they cover no other name and no pin; the marked place always has its name. With `G` the tool is a step of the left column, but not of the tools under the verses, because it belongs to the chapter.

The list carries the whole content, so the map is an addition for keyboard and screen reader users, not the only way.

## Proposed components (need approval, then `Components.md`)

- `PlaceMap`: SVG map with pins, circles and area names, sections, light and dark via design tokens. Marked place passed as its own prop, pins memoized.
- `PlaceLocation`: certainty, modern name or candidates, links. Used in the word detail and the list.
- `ChapterPlaces`: the study tool, owns the marked place.
