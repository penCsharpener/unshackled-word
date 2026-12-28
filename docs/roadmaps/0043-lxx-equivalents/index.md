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

0043.2 (0.28.0), 0043.3 (0.28.1), 0043.4 and 0043.4f (0.28.2), 0043.5 and 0043.5f (0.28.3) implemented; next is 0043.6. **Open: the maintainer's hand check of the 200 matches** (`temp/lxx/lxx-equivalents-sample.tsv`), postponed on 2026-12-28. Until it is done, all read API and UI of 0043.4 to 0043.7 is for `Admin`/`Maintainer` only. An AI pre-check found 4.5 % clear errors ([02a](02a-measurements.md#error-rate-of-the-sample)); it does not replace the hand check. It led to one more rule: a Greek article counts only for a Hebrew article ([03](03-matching-and-model.md#matching-rule)).

`GET lxx/chapter` for Psalm 119 with the MACULA links (2,081 words, 1,205 with a link; measured with .NET's fastest level): brotli 44.1 → 48.8 kB, gzip 66.4 → 73.4 kB, uncompressed 420 → 457 kB. Only `Admin`/`Maintainer` get the larger answer.

0043.1 decided on 2026-12-27: the maintainer accepts MACULA's stated CC BY 4.0 licence for `greek`/`greekstrong`, although the edition and alignment behind them are unknown (possibly CATSS).
