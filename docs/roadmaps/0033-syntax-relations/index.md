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

Done: 0033.1-0033.6 (versions 0.18.0 to 0.18.4). 0033.2 click dummy approved; 0033.3 download and raw import (0.18.0); 0033.4 heads, labels, alignment and the `syntax-check` verb (0.18.1); 0033.5 endpoint `api/syntax/chapter` (0.18.2); 0033.5f side panel "Satzbau" (0.18.3); 0033.6 About attribution, docs, cleanup (0.18.4). Measured alignment with STEP: 98.9 % (Greek and Hebrew; Hebrew 99.96 % since 0.26.5, see [Section marks](#section-marks-2026-12-26-version-0265)). Finding: in Gen 1:5 the second קָרָא has the implied subject אֱלֹהִים from the same verse (real MACULA `subjref`; the first verb's subject is an ordinary `s`).

Deviations from the plan:
- The MACULA import is an optional `SeedStep` (not run by group/all or the SeedDb CLI default), not a default Ersteinrichtung entry.
- A `MaculaImports` table (commit marker per language) was added next to the two token tables.
- Hover highlighting uses a hover store (`lib/bible/syntaxHover.ts`) instead of verse-row state, so a hover re-renders only the changed words.
- The arcs toggle "Bögen" (all / on hover, remembered in `uw.syntax.arcs`) is built (0.18.6) in the rail legend of the Satzbau mode.
- The attribution footer is the page-level file `pages/chapter/SyntaxFooter.tsx`, not part of `SyntaxVerse`.

Review (0.18.5): the STEP re-import hook (`StepDataBibleTextImporter.RealignMaculaIfNeededAsync`) has its own tests; Hebrew muted words name the WLC instead of Nestle 1904; the tip strip width is a token (`--container-tip-strip`).

## Section marks (2026-12-26, version 0.26.5)

STEP appends the Hebrew section marks (a lone ס, פ or ׆) to the last word of a paragraph (3,161 words, `לָמַֽס׃ ס` in Lam 1:1), so those words found no
MACULA counterpart. `MaculaStepAligner.AlignVerse` now leaves the marks out, for this import and the speaker import (0041.3), which had its own copy.
Measured with `syntax-check` on a fresh database, MACULA words aligned before and after (Greek unchanged: 136,287 of 137,779, 98.92 %):

| Book | MACULA words | Before | After | Gained |
|---|---|---|---|---|
| GEN | 20,613 | 20,514 (99.52 %) | 20,606 (99.97 %) | 92 |
| EXO | 16,714 | 16,545 (98.99 %) | 16,709 (99.97 %) | 164 |
| LEV | 11,950 | 11,845 (99.12 %) | 11,949 (99.99 %) | 104 |
| NUM | 16,413 | 16,252 (99.02 %) | 16,410 (99.98 %) | 158 |
| DEU | 14,295 | 14,124 (98.80 %) | 14,292 (99.98 %) | 168 |
| JOS | 10,051 | 9,957 (99.06 %) | 10,051 (100.00 %) | 94 |
| JDG | 9,885 | 9,789 (99.03 %) | 9,881 (99.96 %) | 92 |
| RUT | 1,295 | 1,290 (99.61 %) | 1,291 (99.69 %) | 1 |
| 1SA | 13,262 | 13,088 (98.69 %) | 13,259 (99.98 %) | 171 |
| 2SA | 11,042 | 10,889 (98.61 %) | 11,035 (99.94 %) | 146 |
| 1KI | 13,140 | 13,032 (99.18 %) | 13,140 (100.00 %) | 108 |
| 2KI | 12,282 | 12,190 (99.25 %) | 12,273 (99.93 %) | 83 |
| 1CH | 10,749 | 10,483 (97.53 %) | 10,741 (99.93 %) | 258 |
| 2CH | 13,315 | 13,137 (98.66 %) | 13,305 (99.92 %) | 168 |
| EZR | 3,754 | 3,616 (96.32 %) | 3,751 (99.92 %) | 135 |
| NEH | 5,313 | 5,190 (97.68 %) | 5,310 (99.94 %) | 120 |
| EST | 3,045 | 3,021 (99.21 %) | 3,044 (99.97 %) | 23 |
| JOB | 8,343 | 8,303 (99.52 %) | 8,342 (99.99 %) | 39 |
| PSA | 19,589 | 19,574 (99.92 %) | 19,574 (99.92 %) | 0 |
| PRO | 6,915 | 6,860 (99.20 %) | 6,912 (99.96 %) | 52 |
| ECC | 2,987 | 2,983 (99.87 %) | 2,987 (100.00 %) | 4 |
| SNG | 1,251 | 1,227 (98.08 %) | 1,247 (99.68 %) | 20 |
| ISA | 16,933 | 16,717 (98.72 %) | 16,926 (99.96 %) | 209 |
| JER | 21,836 | 21,520 (98.55 %) | 21,824 (99.95 %) | 304 |
| LAM | 1,540 | 1,450 (94.16 %) | 1,539 (99.94 %) | 89 |
| EZK | 18,731 | 18,535 (98.95 %) | 18,719 (99.94 %) | 184 |
| DAN | 5,919 | 5,881 (99.36 %) | 5,911 (99.86 %) | 30 |
| HOS | 2,381 | 2,361 (99.16 %) | 2,381 (100.00 %) | 20 |
| JOL | 957 | 951 (99.37 %) | 957 (100.00 %) | 6 |
| AMO | 2,042 | 2,012 (98.53 %) | 2,042 (100.00 %) | 30 |
| OBA | 291 | 291 (100.00 %) | 291 (100.00 %) | 0 |
| JON | 688 | 685 (99.56 %) | 688 (100.00 %) | 3 |
| MIC | 1,396 | 1,380 (98.85 %) | 1,396 (100.00 %) | 16 |
| NAM | 558 | 555 (99.46 %) | 558 (100.00 %) | 3 |
| HAB | 671 | 661 (98.51 %) | 670 (99.85 %) | 9 |
| ZEP | 767 | 762 (99.35 %) | 767 (100.00 %) | 5 |
| HAG | 600 | 593 (98.83 %) | 600 (100.00 %) | 7 |
| ZEC | 3,128 | 3,090 (98.79 %) | 3,127 (99.97 %) | 37 |
| MAL | 876 | 869 (99.20 %) | 876 (100.00 %) | 7 |
| **All** | 305,517 | 302,222 (98.92 %) | 305,381 (99.96 %) | 3,159 |

Of STEP's 305,648 Hebrew words, 305,381 (99.91 %) have a counterpart now. The result of the speaker import is identical to before.

**Existing installations:** the update alone changes nothing. Run the step `macula` once on the setup page (`/edit/setup`; it is re-runnable since this
version): with an unchanged commit it downloads and reloads nothing, only aligns again (about 10 s) and writes the changed rows. The SeedDb verb
`syntax-check` does the same, and so does the next STEP import that inserts words.

## First check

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
