# Speakers (roadmap 0041)

| File | Content | Licence |
|---|---|---|
| `speakers.csv` | `Key,NameDe,NameEn,ColorRank`: one line per person or group, German and English name, fixed colour rank (empty for Jesus) | German names, merging and ranks CC0; `Key` and `NameEn` largely follow the Glyssen names, MIT, see `LICENSE-Glyssen.txt` |
| `source-names.csv` | `SourceName,Key`: the speaker names of the downloaded data and the speaker each one means | MIT, see `LICENSE-Glyssen.txt` |
| `tags.csv`, `run-items.csv`, `app-speakers.csv` | our own speaker tags, AI answers and speakers created in the app; written by the export, header only so far | CC0 |

The English names come from [sillsdev/Glyssen](https://github.com/sillsdev/Glyssen) (`CharacterVerse.txt`, commit `504e1435`) and
[Clear-Bible/speaker-quotations](https://github.com/Clear-Bible/speaker-quotations) (commit `b09e308a`, CC BY 4.0, © 2023 Clear Bible, Inc), which uses the same names.
The speech spans of both are downloaded on the fly and are not part of this repository.

`ColorRank` was measured once (covered words over the whole Bible) and is fixed data: it is not recomputed, so colours never jump. Append new speakers with the next free rank.
Keys never change. After a manual edit update `assets/seed/manifest.json` (see `docs/seed-manifest.md`).
