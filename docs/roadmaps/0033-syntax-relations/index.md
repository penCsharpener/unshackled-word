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

## Status (2026-11-30)

Done: 0033.1-0033.6 (versions 0.18.0 to 0.18.4). 0033.2 click dummy approved; 0033.3 download and raw import (0.18.0); 0033.4 heads, labels, alignment and the `syntax-check` verb (0.18.1); 0033.5 endpoint `api/syntax/chapter` (0.18.2); 0033.5f side panel "Satzbau" (0.18.3); 0033.6 About attribution, docs, cleanup (0.18.4). Measured alignment with STEP: 98.9 % (Greek and Hebrew). Finding: in Gen 1:5 the second קָרָא has the implied subject אֱלֹהִים from the same verse (real MACULA `subjref`; the first verb's subject is an ordinary `s`).

Deviations from the plan:
- The MACULA import is an optional `SeedStep` (not run by group/all or the SeedDb CLI default), not a default Ersteinrichtung entry.
- A `MaculaImports` table (commit marker per language) was added next to the two token tables.
- Hover highlighting uses a hover store (`lib/bible/syntaxHover.ts`) instead of verse-row state, so a hover re-renders only the changed words.
- The arcs toggle "Bögen" (all / on hover, remembered in `uw.syntax.arcs`) is built (0.18.6) in the rail legend of the Satzbau mode.
- The attribution footer is the page-level file `pages/chapter/SyntaxFooter.tsx`, not part of `SyntaxVerse`.

Review (0.18.5): the STEP re-import hook (`StepDataBibleTextImporter.RealignMaculaIfNeededAsync`) has its own tests; Hebrew muted words name the WLC instead of Nestle 1904; the tip strip width is a token (`--container-tip-strip`).

History of the first check (0033.1): The plan was first written with our own tables, editing, AI runs and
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
