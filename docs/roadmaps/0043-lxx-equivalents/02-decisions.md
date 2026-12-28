# 0043 · Decisions

## Given

- Derived data: write only certain results, skip ambiguous ones, no guesses.
- MACULA is CC BY 4.0. It is rebuilt by SeedDb and never part of the CC0 seed.
- **The hand check of the sample is postponed** (maintainer, 2026-12-28). 0043.3 and later go on without it, on the AI pre-check in [02a](02a-measurements.md#error-rate-of-the-sample).
- **Maintainers only until that check is done** (maintainer, 2026-12-28): every endpoint, field and UI element of 0043.4 to 0043.7 is for `Admin`/`Maintainer`. Everyone else gets the same answer as on an installation without MACULA. Opening it to the public is a decision of its own afterwards.
- **A Greek article only for a Hebrew article** (maintainer, 2026-12-28, precision over coverage): see [03](03-matching-and-model.md#matching-rule), rule 7.
- **Swete's text is shown as it is** (2026-12-28): book openings stay in unaccented capitals (ΕΝ ΑΡΧΗ in Gen 1:1). The spelling of the source is not altered; only punctuation is left out.

## Assumptions (not asked, change them here)

- **Swete is the text, MACULA only the pointer.** The app never shows MACULA's Greek spelling. It uses it to find the word in the Swete verse and shows Swete's form. This removes the broken spellings ([02a](02a-measurements.md#broken-spellings)) and keeps one Greek text in the app.
- **MACULA stays a separate layer.** It lives in columns of `MaculaHebrewTokens`. `LxxHebrewLinks` holds only our own confirmed and proposed links, because its export (`links.csv`) is CC0.
- **A confirmed link wins.** Where an LXX word or a Hebrew word has a confirmed link, the app shows that one and ignores MACULA for this word.
- **Public later, with its origin named.** After the hand check everyone may see the equivalents (until then see "Given"), marked "Zuordnung: MACULA, nicht von uns geprüft", as "Satzbau" does. Rule 0028 "public sees confirmed tags only" is about our proposals and stays unchanged.
- **Two levels of certainty,** `word` and `form`, defined in [03](03-matching-and-model.md#matching-rule). Anything else is not stored as a result.
- **Daniel uses the Old Greek** (`og`), because MACULA's words come from it ([02a](02a-measurements.md#match-with-swete)). With Theodotion chosen, Daniel shows no MACULA links.
- **No new `SeedCatalog` entry.** The data comes with the optional step `macula`. Without it, every place looks as today.
- **Version and migration:** the first commit bumps to the next free minor version (0.28.0 if 0042 is still on 0.27.x), migration `0087` if still free.

## Findings in the code

- `MaculaTsvParser` finds columns by header name, so two more need no format change.
- `MaculaImporter` skips a language whose commit is unchanged. New columns would stay empty on every existing installation; the fix is in [03](03-matching-and-model.md#reload-without-a-new-commit).
- `MaculaDownloader.DownloadAsync(includeNodes: false)` exists, so a refresh needs the TSVs (104 MB), not the trees (about 800 MB).
- `StepWordId` is set for 470,431 of 475,911 morphemes and is computed again after a STEP import. It also bridges the numbering: MACULA counts in Hebrew versification, `StepHebrewWords.LxxRefId` and `LxxVerses.LxxRefId` both use the STEP key. No verse conversion is needed.
- The catalog runs `macula` after `books` only, so the LXX text may be loaded before or after it. Matching must be callable from both sides.
- `GET lxx/chapter` already returns `hebrewWordIds` per word, and `lxxHebrewWordIds` feeds the hover marks in the reader and the book view.
- `SpeakerConsistencyService` and the speaker colours of LXX words also read `hebrewWordIds`. MACULA links therefore need a field of their own, or they would change speaker colours.
