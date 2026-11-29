# Roadmap 0033: Syntax relations from MACULA

Folder roadmap (see `.claude/skills/roadmap-folder`). Supersedes [0004-original-word-relations.md](../0004-original-word-relations.md).

| File | Content |
|---|---|
| [01-goal.md](01-goal.md) | What is missing, end state, out of scope |
| [02-decisions.md](02-decisions.md) | Decisions (2026-11-29), licence, labels, code findings |
| [03-import-and-model.md](03-import-and-model.md) | Sources, token tables, head derivation, alignment |
| [04-ui.md](04-ui.md) | Side panel mode "Satzbau" |
| [05-tasks.md](05-tasks.md) | Task table |
| [06-risks.md](06-risks.md) | Risks worth naming before starting |

## Status (2026-11-29)

0033.1 is done; nothing else is implemented. The plan was first written with our own tables, editing, AI runs and
CSV exchange; after the check the maintainer chose MACULA only (no LXX) and the roadmap was rewritten.

The check ran as a throwaway Python script against the dev DB, not as the SeedDb verb (that verb comes with 0033.4).
Report: `temp/syntax/macula-alignment.tsv` (per book); downloads in `temp/SeedData/Macula/` (`commit.txt`).

| | Greek NT (Nestle 1904) | Hebrew OT (WLC) |
|---|---|---|
| Tokens / words | 137,779 words | 475,911 morphemes = 305,517 words |
| Aligned 1:1 with STEP words | 98.9 % of MACULA; 98.6 % of STEP's NA28 words (96.0 % of all STEP words, the rest are TR/Byz-only) | 98.9 % both ways; lowest Lam 94.2 %, Ezra 96.3 % |
| Pronoun referents | personal 98 %, relative 68 %, demonstrative 65 %; 96.4 % of referents usable | pronominal suffixes 96 %, pronouns 77 %; 95.7 % usable |
| Implied subjects (`subjref`) | 10,232 of 19,419 finite verbs; 94.8 % usable | 42,835 verbs; 96.7 % usable |

Licence: CC BY 4.0, © Biblica. Details in [02-decisions.md](02-decisions.md#consequences).
