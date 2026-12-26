# Roadmap 0041: Who is speaking (speaker colours)

Folder roadmap (see the `roadmap-folder` skill): open only the file you need.

| File | Content |
|---|---|
| [01-goal.md](01-goal.md) | What is missing, end state, out of scope |
| [02-decisions.md](02-decisions.md) | Maintainer decisions, assumptions, sources and licences, measurements |
| [03-import-and-model.md](03-import-and-model.md) | Download, alignment, gap filling, tables, seed |
| [03b-seed.md](03b-seed.md) | Seed of the own layer: files, what is exported, import rules |
| [04-reader.md](04-reader.md) | Colour rule, German words, endpoint, reader UI |
| [05-editing-and-ai.md](05-editing-and-ai.md) | Editor, suggestions, review |
| [05a-ai-run.md](05a-ai-run.md) | AI run: selection, package, prompt, answer rules, executor |
| [05b-ai-review.md](05b-ai-review.md) | AI run: tables, accept/change/reject, endpoints |
| [05c-ai-calibration.md](05c-ai-calibration.md) | AI run: counts, calibration, estimate and cost |
| [05d-ai-frontend.md](05d-ai-frontend.md) | AI run: start dialog, progress, tab "KI-Vorschläge" |
| [06-tasks.md](06-tasks.md) | Task table |
| [07-risks.md](07-risks.md) | Risks worth naming before starting |
| [click-dummy.html](click-dummy.html) | Click dummy of 0041.1f: reader, legend, word detail, editor, colour panel. Open it in a browser. |

## Status (2026-12-26)

Done: 0041.1f click dummy (approved by the maintainer on 2026-12-26), 0041.2 speaker list (0.26.0): 1,236 speakers for 1,283 source names. The German names still need to be read by the maintainer. 0041.3 source data (0.26.1): step `speaker-source`, 99.69 % (OT) and 99.95 % (NT) of the source words aligned with STEP, measured against a database ([02](02-decisions.md#measured-against-the-database-00413-2026-12-25)). 0041.3b repair of dialogue verses and casting hints (0.26.3): 6,362 speeches keep the speaker of the source, 345 were corrected, 563 opened; on 72 fresh hand-checked dialogue speeches 37 are right, 0 wrong, 35 open ([02](02-decisions.md#after-the-repair-00413b-2026-12-26)). Existing installations run the setup step `speaker-source` once more. 0041.4 chapter endpoint (0.26.2): `GET api/speakers/chapter`; Matthew 22:15–46 matches the hand-set speakers of the click dummy in all 527 words. 0041.4f speaker colours in the running text (0.26.4): menu "Aa", legend, checked in a browser against imported data; ([deviations](04-reader.md#built-in-00414f)). 0041.5f (0.26.6): colours in the book view with the legend in the page bar, in "Grundtext", the speaker in the word detail, attribution on the About page; checked in a browser against imported data ([deviations](04-reader.md#built-in-00415f)). Open for the maintainer: the hand-checked speeches in `tests/.../Speakers/Fixtures/dialogue-speeches.csv` are an AI's judgement and should be spot-checked; some spans of the source stop a word short (John 8:51, Acts 2:12), which own tags (0041.6) can correct.

0041.5g (0.26.12): the speaker colours also in "Satzbau", "LXX" and the eye view, checked in a browser against imported data, and the report `speaker-check`; 5 German words changed with its two fixes ([numbers](04-reader.md#consistency-check)). Septuagint colours need confirmed links: the seed has 30.

0041.6 own tags, backend (0.26.7): tables `SpeakerWordTags` and `SpeakerTagAudit`, `PUT`/`DELETE api/speakers/tags`, `GET/POST api/speakers`, confirmed tags win in the chapter answer ([contracts](05-editing-and-ai.md#endpoints)).

The maintainer paused the roadmap after 0041.5f and resumed it on 2026-12-26. 0041.6f editor for maintainers (0.26.8): verse action "Sprecher bearbeiten", checked in a browser against imported data ([deviations](05-editing-and-ai.md#built-in-00416f)).

0041.7 suggestions, backend (0.26.9): users suggest through the same endpoints, review endpoints and "Offen" ([contracts](05-editing-and-ai.md#built-in-00417-backend)); run `speaker-source` once more to fill its report counts.

0041.7f suggestion UI (0.26.10): users send suggestions from the editor and see their own, review page `/edit/speakers` with "Vorschläge" and "Offen", checked in a browser against imported data ([deviations](05-editing-and-ai.md#built-in-00417f)).

0041.8a (0.26.11): migration 0085, selection, passages, speaker list, package, validator and prompt registration; no run can be started yet. Measured on imported data: 522 passages for `gaps`, 292 for `uncertain`, 134 and 109 requests as in [05c](05c-ai-calibration.md#estimate).

0041.8b (0.26.13): executor, storage, calibration, estimate and the endpoints `runs/estimate`, `runs`, `runs/{runId}/report`; checked against imported data with a local fake provider (estimates within 1 % of [05c](05c-ai-calibration.md#estimate)).

0041.8c (0.26.14): review backend, list, preview and `decide` under `api/maintainer/speakers/ai/proposals` ([endpoints](05b-ai-review.md#endpoints)); checked on Matthew against imported data with a local fake provider.

0041.8f (0.26.15): tab "KI-Vorschläge" on `/edit/speakers` with the run part (start dialog, progress, cancel, resume, report); checked in a browser against imported data with a local fake provider ([deviations](05d-ai-frontend.md#built-in-00418f)).

0041.8g (0.26.16): the review list in the same tab (accept, change, reject, several at once, filters), checked in a browser against imported data with a local fake provider ([deviations](05d-ai-frontend.md#built-in-00418g)); the colours after a save in the editor were also confirmed there for "Grundtext", "Satzbau" and the eye view.

The AI mode `speaker-tag` ([05a](05a-ai-run.md)) uses the prompt draft in `assets/agent-prompts/speaker-tag-v1.md`. No provider has been called yet.

0041.9/9f (0.26.17): seed of the own layer, export and import ([03b](03b-seed.md)); checked with two fresh databases (all chapters equal after export and import) and in a browser.

Not started: 0041.10 the real AI run, 0041.11 final review and docs. The open speeches (768 verses) stay without colour until a maintainer sets them. Also open for the maintainer: whether keys and English names in `speakers.csv` stay labelled MIT (Glyssen).
