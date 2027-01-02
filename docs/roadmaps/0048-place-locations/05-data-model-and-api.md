# 0048 · Data model and API

## Tables (migration 0096)

```
GeoPlaces  --<  GeoPlaceCandidates
    |
    +------<  GeoPlaceVerses  -->  StepPlaceLexicon."Strongs"
GeoImports (one row per import)
```

- `GeoPlaces`: `Id` varchar(10) PK (dataset id, such as `aea17b7`), `Name`, `UrlSlug`, `Type`, `Certainty` (`secure`, `disputed`, `unknown`), `ModernName`, `Longitude`, `Latitude`, `PointKind` (`point`, `settlement`, `center`, `region`), `RadiusMeters`. Check constraint: coordinates are set only when `Certainty` is `secure`.
- Modern name: the dataset often names only a location in or beside the place (`modifier` of the resolution), such as Jerusalem for Judea or Ain Shams for Egypt. For a `settlement` and a `center` that name is kept, because the text says "In …" or "Im Umkreis von …". For a `point` or `region` `ModernName` stays empty (67 places).
- `GeoPlaceCandidates`: `GeoPlaceId`, `Position`, `ModernName`, `Score`. No coordinates.
- `GeoPlaceVerses`: `StepStrongs` varchar(20), `HebRefId` (reader counting), `GeoPlaceId`, `LxxRefId` (English counting). Primary key `StepStrongs`, `HebRefId`, `LxxRefId`; index on `HebRefId`. An English verse that spans two reader verses gives two rows.
- `GeoImports`: `Commit`, `ImportedAt`, number of matches and count per skip reason.

`StepStrongs` has no foreign key, because a new STEP import replaces the lexicon rows. Only places with a match are stored: 1,017 places and 6,971 verse rows. A secure place whose point was dropped for its OpenStreetMap origin is stored as `unknown` with `ModernName`, so the reader still gets the name.

## Import step `place-locations`

- `SetupGroups.Other`, `SetupSources.Download`, depends on `step-lexicon` and the step that fills `BibleVerseCountingMapping`, re-runnable. Settings: repository and full commit hash, as for `Speakers`.
- Downloads to `temp/SeedData/Geocoding`, and reads the cached STEP file for the name column and all references. If the STEP file is missing, the step fails with the name of the step to run first.
- Pure classes without IO, so they can be tested: dataset reader, `PlaceMatcher`, `LocationCertainty`.
- The dataset is untrusted input: unknown enum values, coordinates out of range and broken lines are logged and skipped. Its description fields contain markup and are not imported.
- All rows are replaced in one transaction. An import that matches fewer than 5,500 pairs is rejected and keeps the old rows.
- Skip check: same dataset commit and same hash of the STEP file.

## API

- Word detail: `entity` gets an optional `location` `{ certainty, modernName, longitude, latitude, pointKind, radiusMeters, candidates[], sourceUrl }`. Looked up by the Strong's number of the place's lexicon entry and the verse of the word. Absent without a match, and when two dataset places fall on one reader verse. `candidates` holds `{ modernName, score }`, best first, and is empty for a secure place.
- `GET api/places/chapter/{bibleBookId}/{chapter}` (path as for `speakers/chapter`): public, one entry per dataset place of the chapter with `id`, `name`, its verse numbers in reader counting and the same `location` object, in the order of the first verse. The dataset numbers places of one name ("Gilead 1"); the number stays only when the chapter has several of them ("Antioch 1", "Antioch 2" in Acts 13). 404 for a book outside 1 to 66, 400 for a chapter the book does not have.
- `sourceUrl` is `https://www.openbible.info/geo/ancient/{id}/{slug}`, built on the server from checked values.
