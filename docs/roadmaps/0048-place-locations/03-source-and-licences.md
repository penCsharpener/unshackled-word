# 0048 · Source and licences

Checked on 2027-01-02 in a fresh clone of both repositories.

## Which repository

`Clear-Bible/Bible-Geocoding-Data` and `openbibleinfo/Bible-Geocoding-Data` have the same head commit, `7eb18a5ee62f27b9b93bd6689ea272d76dd23b8f` (2021-10-31), written by OpenBible.info. Clear-Bible holds an unchanged copy. Use the upstream: same bytes, and corrections would appear there first. Both have been still since 2021, so the data is finished rather than maintained.

## Files

| File | Size | Use |
|---|---|---|
| `data/ancient.jsonl` | 11.5 MB, 1,342 places | yes: names, verses, identifications with scores, link to the STEP name |
| `data/modern.jsonl` | 3.2 MB, 1,596 locations | yes: modern name, origin of the coordinates, precision |
| `data/geometry.jsonl`, `geometry/`, `all.kml` | most of the 170 MB clone | no |
| `data/image.jsonl`, thumbnails | 1.5 MB, 180 MB extra | no |
| `data/source.jsonl` | 0.2 MB | no (bibliography) |

Download the two files by raw URL at the pinned commit, not the repository.

## Licences

| Part | Licence by readme and `license.txt` | Consequence |
|---|---|---|
| The dataset | CC BY 4.0 | Name OpenBible.info, link the licence, say that we selected and changed data |
| OpenStreetMap data in it | ODbL 1.0 (share-alike for databases) | Not stored |
| Images | differs per image | Not used |

What that means for points: every location names the origin of its coordinates (`coordinates_source`). Of the 1,596 locations 938 come from Wikidata, 198 from DAAHL, 113 from MEGA-Jordan, 84 from GeoNames and 51 from OpenStreetMap. The importer drops the point when the origin is `osm`, and when it is a computed representative point of an OpenStreetMap shape. This affects 15 of the 1,017 matched places, among them Azekah; four of them are disputed and have no stored point anyway (details in [04](04-matching.md)).

The other origins have terms of their own, which the dataset does not repeat. We rely on the publisher's CC BY 4.0 statement for them. This is a reading of the licence texts, not legal advice.

The matches we compute are stored next to CC BY data and are not exported as CC0.
