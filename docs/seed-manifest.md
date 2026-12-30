# Seed manifest: checking and recomputing the hashes

`assets/seed/manifest.json` describes the seed export: per kind (`morphology`, `mappings`, `lxx`, `composition`, `strongsGerman`, and so on) the files with row count and SHA-256, plus one `seedVersion` per kind. The importer and the "Importe" page use it to tell whether the seed changed, so a wrong hash or `seedVersion` makes the app treat the seed as a different version, or flags it as corrupt. Check it after every merge that touched `assets/` or the manifest, and after a manual edit of a seed file.

## What the values mean

| Manifest value | Definition | Files |
|---|---|---|
| `baseText.sha256` | SHA-256 of the raw bytes of the base text file | `assets/elberfelder1871-theword-export.txt` (not under `assets/seed/`) |
| `baseText.words` | number of words the Elb1871 parser finds in that file | not covered by the script below |
| `<kind>.files[].sha256` | SHA-256 of the raw bytes of the file | `assets/seed/<path>`; for `mappings` it is `assets/<folder>/<path>` with `folder` = `Elb1871Mappings` |
| `<kind>.files[].rows` | CSV records (not physical lines: `strongs-german/texts.csv` has multi-line records) | |
| `<kind>.seedVersion` | SHA-256 (hex, lowercase) over the text `path TAB sha256 LF` for every file of the kind, in manifest order | see `SeedVersion.Compute` |
| `morphology.seedVersion` | like above, but over `files` followed by `anchorFiles` | `MorphologyExporter.cs` line 49 |
| `exportedAt` | time of the export, not derived from the data | never checked |

Details that cause false alarms:

- Hash the bytes as they are on disk (`sha256sum`, `hashlib`), never re-encoded or with changed line endings. The repo uses LF.
- The `seedVersion` text has a trailing LF after the last line, and the path is exactly the manifest's `path` string (spaces and all, e.g. `morphology/09-1 Samuel.csv`).
- The manifest order is the order used for `seedVersion`. Do not sort.
- `mappings` has no `anchorFiles`; only `morphology` does.

## Check

Run from the repository root. The script is read-only and exits with 1 if anything is wrong.

```bash
python3 -I docs/seed-manifest-check.py
```

The script (`docs/seed-manifest-check.py`) does this:

1. Hash the base text file and compare it with `baseText.sha256`.
2. For each file of every kind in the manifest (every section that has a `files` list, plus `anchorFiles` where present; new kinds are picked up automatically): find it, hash it, compare with `sha256`, count CSV records (minus the header) and compare with `rows`.
3. Recompute every `seedVersion` from the manifest's own `path` and `sha256` values and compare.

If the file hashes all match but a `seedVersion` does not, the `seedVersion` line is stale (typically after a merge conflict resolved to one side). If a file hash does not match, either the file or the manifest line is stale: look at `git log -- <file>` to see which one changed last.

## Recompute

Preferred: re-run the seed export from the maintainer menu, which rewrites the whole manifest.

Manual, when only values are stale and the files are known to be right:

```bash
python3 -I docs/seed-manifest-check.py --fix
```

`--fix` replaces `baseText.sha256`, the `sha256` of every file and every `seedVersion` in place (text replacement, so the formatting and the order stay as they are), and leaves `rows`, `words` and `exportedAt` alone. Review `git diff assets/seed/manifest.json` afterwards: only hash lines should change. Then check `baseText.words` (and `rows` if CSV content changed) by an export run, because the script cannot reproduce the parser's word count.

## After a merge conflict in the manifest

Take either side, then run the check. The file hashes decide which side was right, not the dates; if the check reports only `seedVersion` or `baseText` mismatches, run `--fix`. If it reports file hash mismatches for seed files, one of the merged branches changed seed data without exporting: re-run the export.

## Speakers (`speakers`)

`assets/seed/speakers/speakers.csv` (`Key,NameDe,NameEn,ColorRank`, ordered by rank, Jesus first; CC0) and `source-names.csv` (`SourceName,Key`, ordered by source name; MIT, `LICENSE-Glyssen.txt`). Both are edited by hand, there is no export: after an edit update `rows` of the section and run the check with `--fix`. The setup step `speakers` upserts by `Key` (ids stay, names the files no longer hold are kept and reported).

## Speaker tags (`speakerTags`)

`assets/seed/speakers/tags.csv`, `run-items.csv` and `app-speakers.csv` (CC0), written by the export ("Wartung", "Importe" or `speaker-tags-seed export`), which also writes the section; `rows` is the sum of the three files. Imported by the setup step `speaker-tags-seed`, "Importe" or the verb `speaker-tags-seed import`. Missing files count as empty; with none the step reports that there is no seed. See `docs/roadmaps/0041-speaker-colors/03b-seed.md`.

## Colour layers (`colorLayers`)

`assets/seed/color-layers/` (CC0) holds the colour layers a maintainer picked for the seed (roadmap 0044.11). The repository ships the five files with their header only; `groups.csv` holds all word groups (roadmap 0045.5) and may be missing in seeds written before them. No user, no time, no reason of hiding; `rows` is the sum of the files.

| File | Columns | Order |
|---|---|---|
| `layers.csv` | `SeedKey,Name,Description` | seed key |
| `styles.csv` | `Layer,Style,Name,Background,Brackets,Quotes,QuotesDouble,Underline,DottedUnderline,Box,Circle,MarginLine,Bold,Italic` (`Style` = place in the legend, from 1 without gaps; colours are names) | layer, style |
| `spans.csv` | `Layer,Style,Book,Chapter,Words,German` (words `LxxRefId.Position.Occurrence.WordHash`, corrections `+` or `-` and `HebRefId.Position.WordHash`, separated by spaces) | layer, book, chapter, creation |
| `bulk-tags.csv` | `Layer,Style,Classes,Keys,ExcludedKeys,Exceptions,Groups` (lists separated by spaces; `Groups` = seed keys of word groups, the column may be missing) | layer, order of the rules |
| `groups.csv` | `SeedKey,Name,Description,Keys` (numbers separated by spaces) | seed key |

Export: `POST api/maintainer/colorLayers/seed/export` or `color-layers-seed export`; not part of the "Alles" export, because names and descriptions are free text that somebody should read first. Hidden layers are left out. Import: `POST …/seed/import`, preview `GET …/seed/import/preview`, the setup step `color-layers-seed` or the verb.

- A layer with a local creator is never touched (`conflicts`). A layer without creator is replaced as a whole, but keeps its id, whether it is hidden and whether it is picked. Layers the files lack stay. A new layer comes in picked, so the next export keeps it.
- Word groups are imported before the layers. A group with a local creator, or changed here, is never touched (list `conflictGroups`); no group is deleted. A rule that names a group missing in `groups.csv` is an error.
- Everything is checked before the first write. None of the files: no seed; only some of them: an error.
- Words, corrections and exceptions whose hash does not match are skipped and listed, and so is a reader tag without any word left. Without STEP words or the Elberfelder text the import is skipped as a whole (`no-words`).

## Printed editions (`printLayouts`)

`assets/seed/print-layouts/` records where the pages of printed Bibles begin (roadmap 0040.14), never their text. Only active editions; no user, no time, no suggestion.

| File | Columns | Order |
|---|---|---|
| `editions.csv` | `key,name,firstPage,lastPage,columnsPerPage,linesPerColumn,columnWidthEm,versePerLine,bookStart,evenPagesLeft,openEstimatedPages,isbns,chapterInMargin,indentParagraphs,versePerLineChapters` (ISBN-13s separated by spaces; chapters as ranges of `book * 1000 + chapter`, e.g. `19001-19150 20010-20029`; the last three are optional and off in older files) | key |
| `pages.csv` | `key,page,lineCount,column1HebRefId,column1Position,column1Word,column2HebRefId,column2Position,column2Word` (one line per recorded page) | key, page |
| `breaks.csv` | `key,hebRefId,position,emptyLinesBefore,word` (paragraphs) | key, word |

Export: maintainer job `POST api/maintainer/print-layouts/export`, also part of the "Alles" seed export. Import: `POST api/maintainer/print-layouts/import` (`mirror` = "Exakt wie Datei"), preview `GET …/import/preview`; the setup step `print-layouts-seed` (also SeedDb) applies the files only while there is no edition.

- **Identity:** `key` is `PrintLayouts."SeedKey"`, a UUID. An edition with an unknown key is the local edition that holds one of its ISBNs, which takes over the key; without an ISBN only the key counts. It is left out (a conflict) if its ISBNs point to several local editions, to one that another line stands for, or to a proposed or rejected one. An ISBN held by another edition is not taken over.
- **Local decisions:** a page saved here (`UpdatedByUserId`) or settings set here (`SettingsByUserId`) that differ from the file are kept and listed, also with `mirror`. The files carry no times, so unlike TSK a newer file does not replace a local change. What an import wrote is replaced by the next file.
- **Removed here:** unlike a TSK curation, a page cleared here stays empty (with its paragraphs) and an active edition deleted here is not created again, by key or by one of its ISBNs, also with `mirror`; both are listed (`removedHere`). Tables `PrintLayoutClearedPages` and `PrintLayoutDeletedEditions` (migration 0079) remember them; what an import removes is not remembered. Way back: record the page again, or create the edition again with the same ISBN and import (an edition without an ISBN does not come back).
- **Deleting:** only with `mirror`: editions, pages and paragraphs the files lack. An edition with suggestions stays; proposed and rejected editions are never touched.
- **Checks:** those of saving (settings, ISBNs, page range, line count, column order, words, empty lines). A bad page keeps its local state; bad lines are skipped and named. Quoted words are taken as they are.
