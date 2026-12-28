# 0044 · API and seed

## Endpoints

Slice `Endpoints/ColorLayers`, contracts `Domain.WebApi/ColorLayers`, `Application/Features/ColorLayers`, `Infrastructure/ColorLayers`. Reads are public (anonymous rate limit as elsewhere).

| Route | Who | Task |
|---|---|---|
| `GET api/colorLayers` | all | Layers with name, description, styles, number of tags, `mine`; author name only for signed-in users. Hidden ones only for their creator and maintainers. |
| `GET api/colorLayers/{id}` | all | Styles and bulk tags with keys and counts |
| `GET api/colorLayers/{id}/chapter/{bibleBookId}/{chapter}?level=` | all | What to draw, below. Weak ETag, `no-cache`, like `speakers/chapter` |
| `POST api/colorLayers`, `PUT`/`DELETE …/{id}` | signed in / creator | Layer; `cc0: true` is required on creation |
| `POST …/{id}/styles`, `PUT`/`DELETE …/styles/{styleId}` | creator | For a style in use, delete needs `moveTo` or `withTags=true`, else 409 with the counts |
| `POST …/{id}/spans`, `PUT`/`DELETE …/spans/{spanId}` | creator | Reader tag; answers with the chapter again |
| `POST …/{id}/bulkTags`, `PUT`/`DELETE …/bulkTags/{tagId}` | creator | Keys, excluded keys, word classes, style, order; exceptions may come along on creation |
| `POST api/colorLayers/bulkTags/preview` | signed in | What a rule hits, saved or not: body as above plus `book`, `page`, `onlyExceptions`. Counts of source and German words per Testament and key, and one page of occurrences |
| `PUT`/`DELETE …/bulkTags/{tagId}/exceptions` | creator | One occurrence |
| `PUT api/maintainer/colorLayers/{id}/seed`, `…/hidden` | Admin, Maintainer | Choose for the seed; hide or show, with reason, in the admin log |

"Creator" is checked on the locked layer row. Everybody else, maintainers too, gets 403. A layer without creator refuses every write.

### Writing a reader tag

Body: `styleId`, `bibleBookId`, `chapter`, `level`, and per verse the selected German positions. The **server** computes source words and corrections with the same resolver that reads them; the browser never sends source words. At a level other than the base text, positions are translated through the base position; words that exist only in the revision count through their links.

## Chapter answer

```jsonc
{ "layerId": 3, "updatedAt": "…",
  "tags": [
    { "id": "s12", "styleId": 7, "german": [ { "verse": 11, "from": 3, "to": 6 } ],
      "original": [ { "verse": 11, "from": 2, "to": 4 } ] },
    { "id": "b4", "styleId": 2, "german": [ … ], "original": [ … ] } ] }
```

- Positions as in the speaker answer: `positionInVerse` of `chapterWords`, `position` of `chapterOriginals`; words sharing a position are listed one by one, as `originalShared` does there.
- `s…` reader tag, `b…` bulk tag. Precedence is applied in the browser, which knows the kinds of mark of each style.
- `ColorTagResolver` (pure, `Application/Features/ColorLayers`) does all projection. The queries of `SpeakerChapterRepository` are the starting point; extract what both need instead of copying.
- **Septuagint:** in the browser from linked Hebrew words, as with speakers. A Greek word shows the tags that **all** its linked words have. Only confirmed links at first; MACULA links come with 0044.10.

## Seed

Only layers made by users and picked by a maintainer. The repository ships the files with their header only, so a fresh installation has no layer.

`assets/seed/color-layers/`, CC0, UTF-8, LF, fixed order, keyed by `SeedKey` and order numbers instead of database ids:

| File | Content |
|---|---|
| `layers.csv` | `SeedKey,Name,Description` |
| `styles.csv` | `Layer,Style,Name,` and the marks |
| `spans.csv` | `Layer,Style,Book,Chapter,Words,German`; words as `LxxRefId.Position.Occurrence.WordHash`, corrections as `+`/`-HebRefId.Position.WordHash` |
| `bulk-tags.csv` | `Layer,Style,Classes,Keys,ExcludedKeys,Exceptions` |

- Exported: layers with `InSeed` that are not hidden. **No users, names, emails or dates.** The export page shows name and descriptions once more, because they are free text and may hold personal data.
- Import: validated completely before the first write, one transaction. A layer with a local creator is never touched and is listed as a conflict. A layer without creator is replaced as a whole. Layers missing in the file stay. Words with an unknown hash are skipped and listed.
- Setup step `color-layers-seed` after `step-text`, `elb1871-text` and `ai-mappings`, `wired`, `NothingToImport`; SeedDb verb `color-layers-seed export|import [--dry-run] [--dir DIR]`; `POST api/maintainer/colorLayers/seed/export|import`, `GET …/import/preview`; cards in "Wartung" and "Importe"; manifest section and [seed-manifest.md](../../seed-manifest.md).
