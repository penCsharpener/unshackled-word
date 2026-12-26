# Roadmap 0041: Who is speaking (speaker colours)

Folder roadmap (see the `roadmap-folder` skill): open only the file you need.

| File | Content |
|---|---|
| [01-goal.md](01-goal.md) | What is missing, end state, out of scope |
| [02-decisions.md](02-decisions.md) | Maintainer decisions, assumptions, sources and licences |
| [02a-measurements.md](02a-measurements.md) | Counts of the source data, its two systematic errors, result of the repair |
| [03-import-and-model.md](03-import-and-model.md) | Download, alignment, gap filling, tables, seed |
| [03b-seed.md](03b-seed.md) | Seed of the own layer: files, what is exported, import rules |
| [04-reader.md](04-reader.md) | Colour rule, German words, endpoint, reader UI |
| [05-editing-and-ai.md](05-editing-and-ai.md) | Editor, suggestions, review |
| [05a-ai-run.md](05a-ai-run.md) | AI run: selection, package, prompt, answer rules, executor |
| [05b-ai-review.md](05b-ai-review.md) | AI run: tables, accept/change/reject, endpoints |
| [05c-ai-calibration.md](05c-ai-calibration.md) | AI run: counts, calibration, estimate and cost, steps of the real run |
| [05d-ai-frontend.md](05d-ai-frontend.md) | AI run: start dialog, progress, tab "KI-Vorschläge" |
| [06-tasks.md](06-tasks.md) | Task table |
| [07-risks.md](07-risks.md) | Risks worth naming before starting |
| [click-dummy.html](click-dummy.html) | Click dummy of 0041.1f: reader, legend, word detail, editor, colour panel. Open it in a browser. |

## Status (2026-12-26, 0.26.18)

**Implemented and reviewed: everything except 0041.10.** Each was checked against imported data, the interface in a browser, the AI steps with a local fake provider only.

| Step | Version | Result and deviations |
|---|---|---|
| 0041.1f | – | Click dummy approved by the maintainer on 2026-12-26 |
| 0041.2 | 0.26.0 | 1,236 speakers for 1,283 source names |
| 0041.3, 0041.3b | 0.26.1, 0.26.3 | 99.69 % (OT) and 99.95 % (NT) of the source words aligned; 6,362 speeches kept, 345 corrected, 563 opened; 37 of 72 hand-checked speeches right, 0 wrong, 35 open ([02a](02a-measurements.md)) |
| 0041.4, 0041.4f | 0.26.2, 0.26.4 | Endpoint, colours in the running text ([deviations](04-reader.md#built-in-00414f)) |
| 0041.5f, 0041.5g | 0.26.6, 0.26.12 | Book view, "Grundtext", "Satzbau", "LXX", eye view ([deviations](04-reader.md#built-in-00415f), [numbers](04-reader.md#consistency-check)) |
| 0041.6, 0041.6f | 0.26.7, 0.26.8 | Own tags and editor ([contracts](05-editing-and-ai.md#endpoints), [deviations](05-editing-and-ai.md#built-in-00416f)) |
| 0041.7, 0041.7f | 0.26.9, 0.26.10 | Suggestions and review page ([contracts](05-editing-and-ai.md#built-in-00417-backend), [deviations](05-editing-and-ai.md#built-in-00417f)) |
| 0041.8a–c | 0.26.11, 0.26.13, 0.26.14 | AI mode `speaker-tag`: 522 passages for `gaps`, 292 for `uncertain` ([05a](05a-ai-run.md), [05b](05b-ai-review.md), [05c](05c-ai-calibration.md)) |
| 0041.8f, 0041.8g | 0.26.15, 0.26.16 | Tab "KI-Vorschläge" ([run](05d-ai-frontend.md#built-in-00418f), [review](05d-ai-frontend.md#built-in-00418g)) |
| 0041.9, 0041.9f | 0.26.17 | Seed of the own layer ([03b](03b-seed.md)) |
| 0041.11 | 0.26.18 | Final review; fixes: a start that breaks off no longer blocks later runs, a broken character in an AI answer costs only its field, lock order of the seed import, unique labels in the AI list, no colours in its speaker choice, no "Bewertung" for speaker runs |

**Existing installations** run the migrations (0081–0086) and, once, the setup steps `speakers`, `speaker-source` and `speaker-tags-seed`. Whoever imported `speaker-source` before 0.26.9 runs it again (repair of 0.26.3, report counts of 0.26.9).

**Not done: 0041.10**, the real, paid AI run. The maintainer starts it: [steps](05c-ai-calibration.md#the-real-run-004110). No provider has been called yet; 768 verses stay without colour until then.

**Open for the maintainer:**

- Read the German names of the 100 most frequent speakers in `speakers.csv` (condition of 0041.2, not met).
- Spot-check the hand-checked speeches in `tests/UnshackledWord.Tooling.SeedDb.Tests/Speakers/Fixtures/dialogue-speeches.csv`: they are an AI's judgement.
- Decide whether keys and English names in `speakers.csv` stay labelled MIT (Glyssen) or are reworded ([02](02-decisions.md#sources)).
- Septuagint colours need confirmed links; the seed has 30.
- Some spans of the source stop a word short (John 8:51, Acts 2:12); own tags can correct them.

**Accepted:** the server's run notes are English in the German interface, as in all AI modes.
