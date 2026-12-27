# Roadmap 0043: Septuagint equivalent per Hebrew word

Folder roadmap (see the `roadmap-folder` skill): open only the file you need.

| File | Content |
|---|---|
| [01-goal.md](01-goal.md) | What is missing, end state, out of scope |
| [02-decisions.md](02-decisions.md) | Assumptions (nothing was asked), findings in the code |
| [02a-measurements.md](02a-measurements.md) | Coverage and quality of the MACULA columns, match with Swete |
| [03-matching-and-model.md](03-matching-and-model.md) | Import, reload without a new commit, matching rule, columns |
| [04-api-and-ui.md](04-api-and-ui.md) | Endpoints, word detail, LXX panel, Strong's page, review page, proposed components |
| [05-tasks.md](05-tasks.md) | Task table |
| [06-risks.md](06-risks.md) | Risks worth naming before starting |
| [07-open-questions.md](07-open-questions.md) | Questions for the maintainer |

## Status (2026-12-27)

0043.2 implemented (0.28.0), waiting for the maintainer to tick the sample (`temp/lxx/lxx-equivalents-sample.tsv`); no 0043.3 before the error rate is in [02a](02a-measurements.md). 0043.1 decided on 2026-12-27: the maintainer accepts MACULA's stated CC BY 4.0 licence for `greek`/`greekstrong`, although the edition and alignment behind them are unknown (possibly CATSS).
