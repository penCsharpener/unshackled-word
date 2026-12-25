# Roadmap 0041: Who is speaking (speaker colours)

Folder roadmap (see the `roadmap-folder` skill): open only the file you need.

| File | Content |
|---|---|
| [01-goal.md](01-goal.md) | What is missing, end state, out of scope |
| [02-decisions.md](02-decisions.md) | Maintainer decisions, assumptions, sources and licences, measurements |
| [03-import-and-model.md](03-import-and-model.md) | Download, alignment, gap filling, tables, seed |
| [04-reader.md](04-reader.md) | Colour rule, German words, endpoint, reader UI |
| [05-editing-and-ai.md](05-editing-and-ai.md) | Editor, suggestions, AI run, review |
| [06-tasks.md](06-tasks.md) | Task table |
| [07-risks.md](07-risks.md) | Risks worth naming before starting |
| [click-dummy.html](click-dummy.html) | Click dummy of 0041.1f: reader, legend, word detail, editor, colour panel. Open it in a browser. |

## Status (2026-12-25)

Done: 0041.1f click dummy (waiting for approval by the maintainer), 0041.2 speaker list (0.26.0): 1,236 speakers for 1,283 source names. The German names still need to be read by the maintainer. 0041.3 source data (0.26.1): step `speaker-source`, 99.69 % (OT) and 99.95 % (NT) of the source words aligned with STEP, measured against a database ([02](02-decisions.md#measured-against-the-database-00413-2026-12-25)). 0041.4 chapter endpoint (0.26.2): `GET api/speakers/chapter`; Matthew 22:15–46 matches the hand-set speakers of the click dummy in all 527 words. Open for the maintainer: the source gives short dialogue replies to the wrong partner in places (Genesis 3:13, 18:5, 18:9, 18:15, 18:28; 1 Samuel 17:37, 17:55, 17:58; John 8:11, 8:19, 8:25, 8:39, 8:41), and some of its spans stop a word short (John 8:51, Acts 2:12); own tags (0041.6) can correct both.
