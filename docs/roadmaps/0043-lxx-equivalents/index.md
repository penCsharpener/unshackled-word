# Roadmap 0043: Septuagint equivalent per Hebrew word

Folder roadmap (see the `roadmap-folder` skill): open only the file you need.

| File | Content |
|---|---|
| [01-goal.md](01-goal.md) | What is missing, end state, out of scope |
| [02-decisions.md](02-decisions.md) | Assumptions, decisions of 2026-12-28, findings in the code |
| [02a-measurements.md](02a-measurements.md) | Coverage and quality of the MACULA columns, match with Swete |
| [03-matching-and-model.md](03-matching-and-model.md) | Import, reload without a new commit, matching rule, columns |
| [04-api-and-ui.md](04-api-and-ui.md) | Endpoints, word detail, LXX panel, Strong's page, review page, proposed components |
| [05-tasks.md](05-tasks.md) | Task table |
| [06-risks.md](06-risks.md) | Risks worth naming before starting |
| [07-open-questions.md](07-open-questions.md) | Questions for the maintainer |

## Status (2026-12-28)

0043.2 (0.28.0), 0043.3 (0.28.1), 0043.4 and 0043.4f (0.28.2), 0043.5 and 0043.5f (0.28.3), 0043.6 and 0043.6f (0.28.4), 0043.7 and 0043.7f (0.28.5), 0043.8 (0.28.6) implemented and reviewed. Only 0043.7a (open to everyone) is left; it waits for the hand check. **Open: the maintainer's hand check of the 200 matches** (`temp/lxx/lxx-equivalents-sample.tsv`), postponed on 2026-12-28. Until it is done, all read API and UI of 0043.4 to 0043.7 is for `Admin`/`Maintainer` only. An AI pre-check found 4.5 % clear errors ([02a](02a-measurements.md#error-rate-of-the-sample)); it does not replace the hand check. It led to one more rule: a Greek article counts only for a Hebrew article ([03](03-matching-and-model.md#matching-rule)).

`GET lxx/chapter` for Psalm 119 with the MACULA links (2,081 words, 1,205 with a link; measured with .NET's fastest level): brotli 44.1 → 48.8 kB, gzip 66.4 → 73.4 kB, uncompressed 420 → 457 kB. Only `Admin`/`Maintainer` get the larger answer.

`GET elberfelder/strongsEquivalents` on the dev database, service without HTTP, first call and median of the next three: H3068 122 and 81 ms, G2962 121 and 103 ms, G2316 57 and 55 ms. No statistics table is needed. H2617 → G1656 139 of 247 places (155 with a number, 21 without, 71 without a certain match), and G1656 → H2617A 139. H4428: 2,140 + 16 + 370 = 2,526.

Check on a fresh database (0043.8, 2026-12-28, a throwaway database, all steps with `macula`): Gen 1:1 has ΕΝ ΑΡΧΗ without further steps, and all 475,911 morphemes have the same form and number as on the dev database (244,665 `word`, 90,157 `form`; checksum). The same result came from an installation with empty columns and `ColumnsVersion` 1 after one run of `macula` (columns filled in 10 s, heads and labels unchanged) and from importing `lxx-text` after `macula`; a repeated run wrote 0 rows. Migration 0087 can run twice.

Kept deviations from the plan: the hand check is postponed (AI pre-check instead), everything is for `Admin`/`Maintainer` only until it is done, 0043.7a is not built, the matching rule for articles is stricter than planned, and Swete's spelling is shown as it is.

0043.1 decided on 2026-12-27: the maintainer accepts MACULA's stated CC BY 4.0 licence for `greek`/`greekstrong`, although the edition and alignment behind them are unknown (possibly CATSS).
